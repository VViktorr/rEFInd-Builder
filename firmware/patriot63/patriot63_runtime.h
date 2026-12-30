/* SPDX-License-Identifier: GPL-3.0-or-later */
/*
 * Patriot 6.3 protocol adapter — portable logic for host tests and a future
 * rEFInd UEFI integration. No firmware services are called in this module.
 */
#ifndef REFIND_BUILDER_PATRIOT63_RUNTIME_H
#define REFIND_BUILDER_PATRIOT63_RUNTIME_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#define PATRIOT63_VENDOR_ID                 UINT16_C(0x2DC8)
#define PATRIOT63_PRODUCT_IDLE              UINT16_C(0x6013)
#define PATRIOT63_PRODUCT_ACTIVE            UINT16_C(0x310B)

#define PATRIOT63_INTERFACE_CLASS           UINT8_C(0xFF)
#define PATRIOT63_INTERFACE_SUBCLASS        UINT8_C(0x5D)
#define PATRIOT63_INTERFACE_PROTOCOL        UINT8_C(0x01)

#define PATRIOT63_REPORT_MIN_LENGTH          20U
#define PATRIOT63_ENDPOINT_MIN_CAPACITY      20U
#define PATRIOT63_ENDPOINT_MAX_CAPACITY      64U

#define PATRIOT63_BUTTON_DPAD_UP             UINT16_C(0x0001)
#define PATRIOT63_BUTTON_DPAD_DOWN           UINT16_C(0x0002)
#define PATRIOT63_BUTTON_DPAD_LEFT           UINT16_C(0x0004)
#define PATRIOT63_BUTTON_DPAD_RIGHT          UINT16_C(0x0008)
#define PATRIOT63_BUTTON_A                   UINT16_C(0x1000)
#define PATRIOT63_BUTTON_B                   UINT16_C(0x2000)
#define PATRIOT63_BUTTON_X                   UINT16_C(0x4000)
#define PATRIOT63_BUTTON_Y                   UINT16_C(0x8000)

#define PATRIOT63_STICK_DEAD_ZONE            8500
#define PATRIOT63_STICK_ACTIVATION           15500

#define PATRIOT63_CONFIG_LENGTH              8U
#define PATRIOT63_ASYNC_QUEUE_CAPACITY        32U
#define PATRIOT63_ASYNC_SAMPLE_CAPACITY       64U

/* TransferResult bits treated as no-data/transient by the Patriot 6.3 poller. */
#define PATRIOT63_TRANSFER_RESULT_TIMEOUT      UINT32_C(0x40)
#define PATRIOT63_TRANSFER_RESULT_NOT_READY    UINT32_C(0x10)

#if (PATRIOT63_ASYNC_QUEUE_CAPACITY & (PATRIOT63_ASYNC_QUEUE_CAPACITY - 1U)) != 0
#error "PATRIOT63_ASYNC_QUEUE_CAPACITY must be a power of two"
#endif

#if PATRIOT63_ASYNC_SAMPLE_CAPACITY < PATRIOT63_ENDPOINT_MAX_CAPACITY
#error "PATRIOT63_ASYNC_SAMPLE_CAPACITY must cover the maximum USB endpoint packet"
#endif
#define PATRIOT63_CONFIG_MAGIC               ((uint8_t)'P')
#define PATRIOT63_CONFIG_VERSION             UINT8_C(60)
#define PATRIOT63_CONTROLLER_MODE_MAX        UINT8_C(6)
#define PATRIOT63_TIMEOUT_PRESET_MAX         UINT8_C(5)
#define PATRIOT63_BOOT_DISPLAY_MAX           UINT8_C(3)

typedef enum {
    PATRIOT63_DEVICE_IDLE = 0,
    PATRIOT63_DEVICE_ACTIVE = 1
} patriot63_device_state;

typedef struct {
    uint16_t vendor_id;
    uint16_t product_id;
    patriot63_device_state state;
} patriot63_device_identity;

typedef struct {
    uint8_t interface_number;
    uint8_t alternate_setting;
    uint8_t endpoint_count;
} patriot63_interface_info;

typedef struct {
    uint8_t address;
    uint16_t max_packet_size;
} patriot63_interrupt_endpoint;

typedef struct {
    uint16_t buttons;
    uint8_t left_trigger;
    uint8_t right_trigger;
    int16_t left_x;
    int16_t left_y;
    int16_t right_x;
    int16_t right_y;
} patriot63_report;

typedef struct {
    uint8_t controller_mode;
    uint8_t timeout_preset;
    bool logging_enabled;
    bool tv_uhd;
    uint8_t boot_display;
    bool auto_switch;
} patriot63_settings;

typedef struct {
    uint8_t data[PATRIOT63_ASYNC_SAMPLE_CAPACITY];
    size_t length;
    uint32_t transfer_result;
    uint32_t generation;
} patriot63_async_sample;

typedef struct {
    patriot63_async_sample samples[PATRIOT63_ASYNC_QUEUE_CAPACITY];
    uint32_t head;
    uint32_t tail;
    uint32_t generation;
    uint32_t dropped;
} patriot63_async_queue;

typedef enum {
    PATRIOT63_INPUT_NONE = 0,
    PATRIOT63_INPUT_UP,
    PATRIOT63_INPUT_DOWN,
    PATRIOT63_INPUT_LEFT,
    PATRIOT63_INPUT_RIGHT,
    PATRIOT63_INPUT_ENTER,
    PATRIOT63_INPUT_ESCAPE,
    PATRIOT63_INPUT_DISPLAY_TOGGLE
} patriot63_menu_input;

typedef struct {
    uint16_t last_held_buttons;
    bool left_stick_armed;
    uint16_t latched_left_stick_buttons;
} patriot63_input_mapper;

/*
 * Parse an 18-byte USB device descriptor. Returns true only for the two
 * documented 2DC8:6013 (idle) and 2DC8:310B (active) receiver identities.
 */
bool patriot63_parse_device_descriptor(
    const uint8_t *descriptor,
    size_t descriptor_length,
    patriot63_device_identity *identity);

/*
 * Validate the active alternate-setting-zero interface and return its
 * advertised endpoint count. The caller must still validate an interrupt-IN
 * endpoint before enabling input.
 */
bool patriot63_parse_active_interface(
    const uint8_t *descriptor,
    size_t descriptor_length,
    patriot63_interface_info *interface_info);

/*
 * Scan the descriptor stream belonging to the selected interface. Unknown
 * descriptors are skipped, malformed descriptors are rejected, and exactly
 * one interrupt-IN endpoint with a 20..64-byte packet size must be found.
 */
bool patriot63_find_interrupt_in_endpoint(
    const uint8_t *descriptors,
    size_t descriptors_length,
    uint8_t expected_endpoint_count,
    patriot63_interrupt_endpoint *endpoint);

/*
 * Find the Patriot 6.3 LED feedback endpoint: interrupt OUT address 0x05,
 * with a packet capacity of at least three bytes. It is optional and is never
 * used for controller input.
 */
bool patriot63_find_led_interrupt_out_endpoint(
    const uint8_t *descriptors,
    size_t descriptors_length,
    uint8_t expected_endpoint_count,
    patriot63_interrupt_endpoint *endpoint);

/*
 * Validate a full candidate. The active PID, interface descriptor and unique
 * interrupt-IN endpoint must all match; idle/docked identity is not active.
 */
bool patriot63_validate_active_receiver(
    const uint8_t *device_descriptor,
    size_t device_descriptor_length,
    const uint8_t *interface_descriptor,
    size_t interface_descriptor_length,
    const uint8_t *endpoint_descriptors,
    size_t endpoint_descriptors_length,
    patriot63_device_identity *identity,
    patriot63_interface_info *interface_info,
    patriot63_interrupt_endpoint *endpoint);

/*
 * Decode the 00 14 report header and XInput button/trigger/axis fields.
 * The reference accepts report lengths from 20 bytes through endpoint capacity.
 */
bool patriot63_parse_report(
    const uint8_t *packet,
    size_t packet_length,
    size_t endpoint_capacity,
    patriot63_report *report);

/* Patriot 6.3 treats timeout/not-ready transfer flags as transient no-data. */
bool patriot63_transfer_result_is_transient(uint32_t transfer_result);
bool patriot63_mode_uses_led_feedback(uint8_t controller_mode);

/*
 * Conservative defaults: controller disabled, rEFInd timeout unchanged,
 * logging enabled, Full HD preference, firmware-selected display and no
 * automatic display switching.
 */
void patriot63_settings_set_defaults(patriot63_settings *settings);

/*
 * Parse the exact eight-byte Patriot 6.3 CFG format. Invalid, truncated,
 * oversized or unknown-version data returns false and leaves conservative
 * defaults in the output structure.
 */
bool patriot63_parse_settings(
    const uint8_t *data,
    size_t data_length,
    patriot63_settings *settings);

/*
 * Single-producer/single-consumer bounded queue for UEFI USB async callbacks.
 * Call reset only after the USB transfer is cancelled and all callbacks have
 * left the producer. Push performs no allocation or firmware service calls.
 */
void patriot63_async_queue_reset(patriot63_async_queue *queue, uint32_t generation);
bool patriot63_async_queue_push(
    patriot63_async_queue *queue,
    uint32_t generation,
    const uint8_t *data,
    size_t length,
    uint32_t transfer_result);
bool patriot63_async_queue_pop(patriot63_async_queue *queue, patriot63_async_sample *sample);
uint32_t patriot63_async_queue_dropped(const patriot63_async_queue *queue);

void patriot63_input_mapper_reset(patriot63_input_mapper *mapper);

/*
 * Convert one validated report into at most one edge-triggered menu action.
 * The left stick emits one action per departure from neutral and must return
 * to the 8,500 dead zone before it can emit again.
 */
patriot63_menu_input patriot63_map_report(
    patriot63_input_mapper *mapper,
    const patriot63_report *report);

#endif /* REFIND_BUILDER_PATRIOT63_RUNTIME_H */
