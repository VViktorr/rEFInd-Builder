/* SPDX-License-Identifier: GPL-3.0-or-later */
/*
 * Patriot 6.3 protocol adapter.
 *
 * The USB IDs, interface tuple, report framing and input thresholds are based
 * on the reviewed Patriot 6.3 reference at:
 * https://github.com/VViktorr/rEFInd-XInput-Pad/commit/56b7c1710073f49036509554fd760d68bdc91393
 *
 * This file contains portable validation and state logic only. UEFI USB I/O,
 * asynchronous callbacks, cancellation and menu dispatch are not implemented
 * here and must be integrated separately.
 */
#include "patriot63_runtime.h"

#include <limits.h>
#include <string.h>

#define USB_DESCRIPTOR_TYPE_DEVICE       UINT8_C(1)
#define USB_DESCRIPTOR_TYPE_INTERFACE    UINT8_C(4)
#define USB_DESCRIPTOR_TYPE_ENDPOINT     UINT8_C(5)
#define USB_ENDPOINT_DIRECTION_IN        UINT8_C(0x80)
#define USB_ENDPOINT_NUMBER_MASK         UINT8_C(0x0F)
#define USB_ENDPOINT_TRANSFER_MASK       UINT8_C(0x03)
#define USB_ENDPOINT_TRANSFER_INTERRUPT  UINT8_C(0x03)
#define USB_INTERFACE_DESCRIPTOR_LENGTH 9U
#define USB_ENDPOINT_DESCRIPTOR_LENGTH   7U
#define USB_DEVICE_DESCRIPTOR_LENGTH     18U

static uint16_t read_le16(const uint8_t *bytes)
{
    return (uint16_t)((uint16_t)bytes[0] | ((uint16_t)bytes[1] << 8));
}

static int16_t read_le_i16(const uint8_t *bytes)
{
    const uint16_t raw = read_le16(bytes);
    int32_t value = (int32_t)raw;

    if ((raw & UINT16_C(0x8000)) != 0) {
        value -= INT32_C(65536);
    }

    return (int16_t)value;
}

static int32_t absolute_axis(int16_t value)
{
    const int32_t widened = (int32_t)value;
    return widened < 0 ? -widened : widened;
}

bool patriot63_parse_device_descriptor(
    const uint8_t *descriptor,
    size_t descriptor_length,
    patriot63_device_identity *identity)
{
    patriot63_device_identity parsed;

    if (identity == NULL) {
        return false;
    }

    identity->vendor_id = 0;
    identity->product_id = 0;
    identity->state = PATRIOT63_DEVICE_IDLE;

    if (descriptor == NULL ||
        descriptor_length < USB_DEVICE_DESCRIPTOR_LENGTH ||
        descriptor[0] != USB_DEVICE_DESCRIPTOR_LENGTH ||
        descriptor[1] != USB_DESCRIPTOR_TYPE_DEVICE) {
        return false;
    }

    parsed.vendor_id = read_le16(&descriptor[8]);
    parsed.product_id = read_le16(&descriptor[10]);

    if (parsed.vendor_id != PATRIOT63_VENDOR_ID) {
        return false;
    }

    if (parsed.product_id == PATRIOT63_PRODUCT_IDLE) {
        parsed.state = PATRIOT63_DEVICE_IDLE;
    } else if (parsed.product_id == PATRIOT63_PRODUCT_ACTIVE) {
        parsed.state = PATRIOT63_DEVICE_ACTIVE;
    } else {
        return false;
    }

    *identity = parsed;
    return true;
}

bool patriot63_parse_active_interface(
    const uint8_t *descriptor,
    size_t descriptor_length,
    patriot63_interface_info *interface_info)
{
    if (interface_info == NULL) {
        return false;
    }

    interface_info->interface_number = 0;
    interface_info->alternate_setting = 0;
    interface_info->endpoint_count = 0;

    if (descriptor == NULL ||
        descriptor_length < USB_INTERFACE_DESCRIPTOR_LENGTH ||
        descriptor[0] != USB_INTERFACE_DESCRIPTOR_LENGTH ||
        descriptor[1] != USB_DESCRIPTOR_TYPE_INTERFACE ||
        descriptor[2] != 0 ||
        descriptor[3] != 0 ||
        descriptor[4] == 0 ||
        descriptor[5] != PATRIOT63_INTERFACE_CLASS ||
        descriptor[6] != PATRIOT63_INTERFACE_SUBCLASS ||
        descriptor[7] != PATRIOT63_INTERFACE_PROTOCOL) {
        return false;
    }

    interface_info->interface_number = descriptor[2];
    interface_info->alternate_setting = descriptor[3];
    interface_info->endpoint_count = descriptor[4];
    return true;
}

bool patriot63_find_interrupt_in_endpoint(
    const uint8_t *descriptors,
    size_t descriptors_length,
    uint8_t expected_endpoint_count,
    patriot63_interrupt_endpoint *endpoint)
{
    size_t offset = 0;
    size_t endpoint_count = 0;
    bool found = false;
    patriot63_interrupt_endpoint candidate = { 0, 0 };

    if (endpoint == NULL) {
        return false;
    }

    endpoint->address = 0;
    endpoint->max_packet_size = 0;

    if (descriptors == NULL || expected_endpoint_count == 0) {
        return false;
    }

    while (offset < descriptors_length) {
        const size_t remaining = descriptors_length - offset;
        const uint8_t descriptor_length = descriptors[offset];
        const uint8_t descriptor_type = remaining >= 2 ? descriptors[offset + 1] : 0;

        if (remaining < 2 || descriptor_length < 2 || descriptor_length > remaining) {
            return false;
        }

        /* Do not inspect endpoint descriptors belonging to the next interface. */
        if (descriptor_type == USB_DESCRIPTOR_TYPE_INTERFACE) {
            break;
        }

        if (descriptor_type == USB_DESCRIPTOR_TYPE_ENDPOINT) {
            uint8_t address;
            uint8_t attributes;
            uint16_t max_packet_size;

            if (descriptor_length != USB_ENDPOINT_DESCRIPTOR_LENGTH) {
                return false;
            }

            ++endpoint_count;
            address = descriptors[offset + 2];
            attributes = descriptors[offset + 3];
            max_packet_size = read_le16(&descriptors[offset + 4]);

            if ((address & USB_ENDPOINT_DIRECTION_IN) != 0 &&
                (address & USB_ENDPOINT_NUMBER_MASK) != 0 &&
                (attributes & USB_ENDPOINT_TRANSFER_MASK) == USB_ENDPOINT_TRANSFER_INTERRUPT &&
                descriptors[offset + 5] == 0 &&
                max_packet_size >= PATRIOT63_ENDPOINT_MIN_CAPACITY &&
                max_packet_size <= PATRIOT63_ENDPOINT_MAX_CAPACITY) {
                if (found) {
                    /* More than one eligible IN endpoint is ambiguous. */
                    return false;
                }

                candidate.address = address;
                candidate.max_packet_size = max_packet_size;
                found = true;
            }
        }

        offset += descriptor_length;
    }

    if (endpoint_count != expected_endpoint_count || !found) {
        return false;
    }

    *endpoint = candidate;
    return true;
}

bool patriot63_find_led_interrupt_out_endpoint(
    const uint8_t *descriptors,
    size_t descriptors_length,
    uint8_t expected_endpoint_count,
    patriot63_interrupt_endpoint *endpoint)
{
    size_t offset = 0;
    size_t endpoint_count = 0;
    bool found = false;
    patriot63_interrupt_endpoint candidate = { 0, 0 };

    if (endpoint == NULL) {
        return false;
    }

    endpoint->address = 0;
    endpoint->max_packet_size = 0;

    if (descriptors == NULL || expected_endpoint_count == 0) {
        return false;
    }

    while (offset < descriptors_length) {
        const size_t remaining = descriptors_length - offset;
        const uint8_t descriptor_length = descriptors[offset];
        const uint8_t descriptor_type = remaining >= 2 ? descriptors[offset + 1] : 0;

        if (remaining < 2 || descriptor_length < 2 || descriptor_length > remaining) {
            return false;
        }

        if (descriptor_type == USB_DESCRIPTOR_TYPE_INTERFACE) {
            break;
        }

        if (descriptor_type == USB_DESCRIPTOR_TYPE_ENDPOINT) {
            uint8_t address;
            uint8_t attributes;
            uint16_t max_packet_size;

            if (descriptor_length != USB_ENDPOINT_DESCRIPTOR_LENGTH) {
                return false;
            }

            ++endpoint_count;
            address = descriptors[offset + 2];
            attributes = descriptors[offset + 3];
            max_packet_size = read_le16(&descriptors[offset + 4]);

            if (address == UINT8_C(0x05) &&
                (attributes & USB_ENDPOINT_TRANSFER_MASK) == USB_ENDPOINT_TRANSFER_INTERRUPT &&
                descriptors[offset + 5] == 0 &&
                max_packet_size >= 3 &&
                max_packet_size <= PATRIOT63_ENDPOINT_MAX_CAPACITY) {
                if (found) {
                    return false;
                }

                candidate.address = address;
                candidate.max_packet_size = max_packet_size;
                found = true;
            }
        }

        offset += descriptor_length;
    }

    if (endpoint_count != expected_endpoint_count || !found) {
        return false;
    }

    *endpoint = candidate;
    return true;
}

bool patriot63_validate_active_receiver(
    const uint8_t *device_descriptor,
    size_t device_descriptor_length,
    const uint8_t *interface_descriptor,
    size_t interface_descriptor_length,
    const uint8_t *endpoint_descriptors,
    size_t endpoint_descriptors_length,
    patriot63_device_identity *identity,
    patriot63_interface_info *interface_info,
    patriot63_interrupt_endpoint *endpoint)
{
    patriot63_device_identity parsed_identity;
    patriot63_interface_info parsed_interface;
    patriot63_interrupt_endpoint parsed_endpoint;

    if (!patriot63_parse_device_descriptor(
            device_descriptor, device_descriptor_length, &parsed_identity) ||
        parsed_identity.state != PATRIOT63_DEVICE_ACTIVE ||
        !patriot63_parse_active_interface(
            interface_descriptor, interface_descriptor_length, &parsed_interface) ||
        !patriot63_find_interrupt_in_endpoint(
            endpoint_descriptors,
            endpoint_descriptors_length,
            parsed_interface.endpoint_count,
            &parsed_endpoint)) {
        return false;
    }

    if (identity != NULL) {
        *identity = parsed_identity;
    }
    if (interface_info != NULL) {
        *interface_info = parsed_interface;
    }
    if (endpoint != NULL) {
        *endpoint = parsed_endpoint;
    }

    return true;
}

bool patriot63_parse_report(
    const uint8_t *packet,
    size_t packet_length,
    size_t endpoint_capacity,
    patriot63_report *report)
{
    patriot63_report parsed;

    if (report == NULL) {
        return false;
    }

    report->buttons = 0;
    report->left_trigger = 0;
    report->right_trigger = 0;
    report->left_x = 0;
    report->left_y = 0;
    report->right_x = 0;
    report->right_y = 0;

    if (packet == NULL ||
        endpoint_capacity < PATRIOT63_REPORT_MIN_LENGTH ||
        endpoint_capacity > PATRIOT63_ENDPOINT_MAX_CAPACITY ||
        packet_length < PATRIOT63_REPORT_MIN_LENGTH ||
        packet_length > endpoint_capacity ||
        packet[0] != 0 ||
        packet[1] != PATRIOT63_REPORT_MIN_LENGTH) {
        return false;
    }

    parsed.buttons = read_le16(&packet[2]);
    parsed.left_trigger = packet[4];
    parsed.right_trigger = packet[5];
    parsed.left_x = read_le_i16(&packet[6]);
    parsed.left_y = read_le_i16(&packet[8]);
    parsed.right_x = read_le_i16(&packet[10]);
    parsed.right_y = read_le_i16(&packet[12]);

    *report = parsed;
    return true;
}

bool patriot63_transfer_result_is_transient(uint32_t transfer_result)
{
    return transfer_result == PATRIOT63_TRANSFER_RESULT_TIMEOUT ||
           transfer_result == PATRIOT63_TRANSFER_RESULT_NOT_READY;
}

bool patriot63_mode_uses_led_feedback(uint8_t controller_mode)
{
    return controller_mode == 2 ||
           controller_mode == 3 ||
           controller_mode == 4 ||
           controller_mode == 6;
}

void patriot63_async_queue_reset(patriot63_async_queue *queue, uint32_t generation)
{
    if (queue == NULL) {
        return;
    }

    /* The caller must cancel the producer and wait for callbacks to finish. */
    __atomic_store_n(&queue->generation, generation, __ATOMIC_RELEASE);
    __atomic_store_n(&queue->head, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&queue->tail, 0, __ATOMIC_RELAXED);
    __atomic_store_n(&queue->dropped, 0, __ATOMIC_RELAXED);
}

bool patriot63_async_queue_push(
    patriot63_async_queue *queue,
    uint32_t generation,
    const uint8_t *data,
    size_t length,
    uint32_t transfer_result)
{
    uint32_t head;
    uint32_t tail;
    uint32_t next;
    patriot63_async_sample *slot;

    if (queue == NULL) {
        return false;
    }

    if (length > PATRIOT63_ASYNC_SAMPLE_CAPACITY || (length != 0 && data == NULL)) {
        __atomic_add_fetch(&queue->dropped, 1, __ATOMIC_RELAXED);
        return false;
    }

    if (__atomic_load_n(&queue->generation, __ATOMIC_ACQUIRE) != generation) {
        return false;
    }

    head = __atomic_load_n(&queue->head, __ATOMIC_RELAXED);
    tail = __atomic_load_n(&queue->tail, __ATOMIC_ACQUIRE);
    next = (head + 1U) & (PATRIOT63_ASYNC_QUEUE_CAPACITY - 1U);

    if (next == tail) {
        __atomic_add_fetch(&queue->dropped, 1, __ATOMIC_RELAXED);
        return false;
    }

    slot = &queue->samples[head];
    if (length != 0) {
        memcpy(slot->data, data, length);
    }
    slot->length = length;
    slot->transfer_result = transfer_result;
    slot->generation = generation;

    __atomic_store_n(&queue->head, next, __ATOMIC_RELEASE);
    return true;
}

bool patriot63_async_queue_pop(patriot63_async_queue *queue, patriot63_async_sample *sample)
{
    if (queue == NULL || sample == NULL) {
        return false;
    }

    for (;;) {
        uint32_t tail = __atomic_load_n(&queue->tail, __ATOMIC_RELAXED);
        uint32_t head = __atomic_load_n(&queue->head, __ATOMIC_ACQUIRE);
        uint32_t generation;

        if (tail == head) {
            return false;
        }

        *sample = queue->samples[tail];
        __atomic_store_n(
            &queue->tail,
            (tail + 1U) & (PATRIOT63_ASYNC_QUEUE_CAPACITY - 1U),
            __ATOMIC_RELEASE);

        generation = __atomic_load_n(&queue->generation, __ATOMIC_ACQUIRE);
        if (sample->generation == generation) {
            return true;
        }
    }
}

uint32_t patriot63_async_queue_dropped(const patriot63_async_queue *queue)
{
    if (queue == NULL) {
        return 0;
    }

    return __atomic_load_n(&queue->dropped, __ATOMIC_ACQUIRE);
}

void patriot63_settings_set_defaults(patriot63_settings *settings)
{
    if (settings == NULL) {
        return;
    }

    settings->controller_mode = 0;
    settings->timeout_preset = 0;
    settings->logging_enabled = true;
    settings->tv_uhd = false;
    settings->boot_display = 0;
    settings->auto_switch = false;
}

bool patriot63_parse_settings(
    const uint8_t *data,
    size_t data_length,
    patriot63_settings *settings)
{
    patriot63_settings parsed;

    if (settings == NULL) {
        return false;
    }

    patriot63_settings_set_defaults(settings);

    if (data == NULL ||
        data_length != PATRIOT63_CONFIG_LENGTH ||
        data[0] != PATRIOT63_CONFIG_MAGIC ||
        data[1] != PATRIOT63_CONFIG_VERSION ||
        data[2] > PATRIOT63_CONTROLLER_MODE_MAX ||
        data[3] > PATRIOT63_TIMEOUT_PRESET_MAX ||
        data[4] > 1 ||
        data[5] > 1 ||
        data[6] > PATRIOT63_BOOT_DISPLAY_MAX ||
        data[7] > 1) {
        return false;
    }

    parsed.controller_mode = data[2];
    parsed.timeout_preset = data[3];
    parsed.logging_enabled = data[4] != 0;
    parsed.tv_uhd = data[5] != 0;
    parsed.boot_display = data[6];
    parsed.auto_switch = data[7] != 0;

    *settings = parsed;
    return true;
}

void patriot63_input_mapper_reset(patriot63_input_mapper *mapper)
{
    if (mapper == NULL) {
        return;
    }

    mapper->last_held_buttons = 0;
    mapper->left_stick_armed = false;
    mapper->latched_left_stick_buttons = 0;
}

static uint16_t left_stick_buttons(
    patriot63_input_mapper *mapper,
    int16_t axis_x,
    int16_t axis_y,
    uint16_t physical_buttons)
{
    const int32_t x = absolute_axis(axis_x);
    const int32_t y = absolute_axis(axis_y);

    if ((physical_buttons & UINT16_C(0x000F)) != 0) {
        mapper->left_stick_armed = false;
        mapper->latched_left_stick_buttons = 0;
        return 0;
    }

    if (x <= PATRIOT63_STICK_DEAD_ZONE && y <= PATRIOT63_STICK_DEAD_ZONE) {
        mapper->left_stick_armed = true;
        mapper->latched_left_stick_buttons = 0;
        return 0;
    }

    if (mapper->left_stick_armed &&
        (x >= PATRIOT63_STICK_ACTIVATION || y >= PATRIOT63_STICK_ACTIVATION)) {
        mapper->left_stick_armed = false;

        if (x >= y) {
            mapper->latched_left_stick_buttons =
                axis_x < 0 ? PATRIOT63_BUTTON_DPAD_LEFT : PATRIOT63_BUTTON_DPAD_RIGHT;
        } else {
            mapper->latched_left_stick_buttons =
                axis_y < 0 ? PATRIOT63_BUTTON_DPAD_DOWN : PATRIOT63_BUTTON_DPAD_UP;
        }
    }

    return mapper->latched_left_stick_buttons;
}

patriot63_menu_input patriot63_map_report(
    patriot63_input_mapper *mapper,
    const patriot63_report *report)
{
    uint16_t stick_buttons;
    uint16_t held_buttons;
    uint16_t pressed_buttons;

    if (mapper == NULL || report == NULL) {
        return PATRIOT63_INPUT_NONE;
    }

    stick_buttons = left_stick_buttons(
        mapper, report->left_x, report->left_y, report->buttons);
    held_buttons = (uint16_t)(report->buttons | stick_buttons);
    pressed_buttons = (uint16_t)(held_buttons & (uint16_t)~mapper->last_held_buttons);
    mapper->last_held_buttons = held_buttons;

    if ((pressed_buttons & PATRIOT63_BUTTON_X) != 0) {
        return PATRIOT63_INPUT_DISPLAY_TOGGLE;
    }
    if ((pressed_buttons & PATRIOT63_BUTTON_Y) != 0) {
        return PATRIOT63_INPUT_ESCAPE;
    }
    if ((pressed_buttons & PATRIOT63_BUTTON_DPAD_UP) != 0) {
        return PATRIOT63_INPUT_UP;
    }
    if ((pressed_buttons & PATRIOT63_BUTTON_DPAD_DOWN) != 0) {
        return PATRIOT63_INPUT_DOWN;
    }
    if ((pressed_buttons & PATRIOT63_BUTTON_DPAD_LEFT) != 0) {
        return PATRIOT63_INPUT_LEFT;
    }
    if ((pressed_buttons & PATRIOT63_BUTTON_DPAD_RIGHT) != 0) {
        return PATRIOT63_INPUT_RIGHT;
    }
    if ((pressed_buttons & PATRIOT63_BUTTON_A) != 0) {
        return PATRIOT63_INPUT_ENTER;
    }
    if ((pressed_buttons & PATRIOT63_BUTTON_B) != 0) {
        return PATRIOT63_INPUT_ESCAPE;
    }

    return PATRIOT63_INPUT_NONE;
}
