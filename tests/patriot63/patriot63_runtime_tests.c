/* SPDX-License-Identifier: GPL-3.0-or-later */
#include "patriot63_runtime.h"

#include <stdio.h>
#include <string.h>

static unsigned int assertion_count;
static unsigned int failure_count;

#define CHECK(name, expression) do { \
    ++assertion_count; \
    if (!(expression)) { \
        ++failure_count; \
        (void)printf("FAIL: %s (line %d)\n", (name), __LINE__); \
    } \
} while (0)

static void set_le16(uint8_t *bytes, uint16_t value)
{
    bytes[0] = (uint8_t)(value & UINT16_C(0x00FF));
    bytes[1] = (uint8_t)(value >> 8);
}

static void make_device_descriptor(uint8_t descriptor[18], uint16_t product_id)
{
    (void)memset(descriptor, 0, 18);
    descriptor[0] = 18;
    descriptor[1] = 1;
    set_le16(&descriptor[8], PATRIOT63_VENDOR_ID);
    set_le16(&descriptor[10], product_id);
}

static void make_active_interface(uint8_t descriptor[9], uint8_t endpoint_count)
{
    const uint8_t value[9] = { 9, 4, 0, 0, endpoint_count, 0xFF, 0x5D, 0x01, 0 };
    (void)memcpy(descriptor, value, sizeof(value));
}

static void make_endpoint(
    uint8_t descriptor[7],
    uint8_t address,
    uint8_t attributes,
    uint16_t max_packet_size)
{
    descriptor[0] = 7;
    descriptor[1] = 5;
    descriptor[2] = address;
    descriptor[3] = attributes;
    set_le16(&descriptor[4], max_packet_size);
    descriptor[6] = 4;
}

static patriot63_report make_report(uint16_t buttons, int16_t left_x, int16_t left_y)
{
    patriot63_report report;

    report.buttons = buttons;
    report.left_trigger = 0;
    report.right_trigger = 0;
    report.left_x = left_x;
    report.left_y = left_y;
    report.right_x = 0;
    report.right_y = 0;
    return report;
}

static void test_device_identity(void)
{
    uint8_t descriptor[18];
    patriot63_device_identity identity;

    make_device_descriptor(descriptor, PATRIOT63_PRODUCT_IDLE);
    CHECK("idle receiver identity is recognised",
          patriot63_parse_device_descriptor(descriptor, sizeof(descriptor), &identity));
    CHECK("idle receiver is marked idle", identity.state == PATRIOT63_DEVICE_IDLE);
    CHECK("idle product ID is preserved", identity.product_id == PATRIOT63_PRODUCT_IDLE);

    make_device_descriptor(descriptor, PATRIOT63_PRODUCT_ACTIVE);
    CHECK("active receiver identity is recognised",
          patriot63_parse_device_descriptor(descriptor, sizeof(descriptor), &identity));
    CHECK("active receiver is marked active", identity.state == PATRIOT63_DEVICE_ACTIVE);

    make_device_descriptor(descriptor, UINT16_C(0x1234));
    CHECK("unknown product ID is rejected",
          !patriot63_parse_device_descriptor(descriptor, sizeof(descriptor), &identity));

    make_device_descriptor(descriptor, PATRIOT63_PRODUCT_ACTIVE);
    set_le16(&descriptor[8], UINT16_C(0x1234));
    CHECK("unknown vendor ID is rejected",
          !patriot63_parse_device_descriptor(descriptor, sizeof(descriptor), &identity));
    CHECK("short device descriptor is rejected",
          !patriot63_parse_device_descriptor(descriptor, 17, &identity));

    make_device_descriptor(descriptor, PATRIOT63_PRODUCT_ACTIVE);
    descriptor[1] = 4;
    CHECK("wrong device descriptor type is rejected",
          !patriot63_parse_device_descriptor(descriptor, sizeof(descriptor), &identity));
    CHECK("null output pointer is rejected",
          !patriot63_parse_device_descriptor(descriptor, sizeof(descriptor), NULL));
}

static void test_active_interface(void)
{
    uint8_t descriptor[9];
    patriot63_interface_info info;

    make_active_interface(descriptor, 2);
    CHECK("active interface tuple is recognised",
          patriot63_parse_active_interface(descriptor, sizeof(descriptor), &info));
    CHECK("interface zero is selected", info.interface_number == 0);
    CHECK("alternate setting zero is selected", info.alternate_setting == 0);
    CHECK("advertised endpoint count is returned", info.endpoint_count == 2);

    make_active_interface(descriptor, 1);
    descriptor[2] = 1;
    CHECK("non-zero interface number is rejected",
          !patriot63_parse_active_interface(descriptor, sizeof(descriptor), &info));

    make_active_interface(descriptor, 1);
    descriptor[3] = 1;
    CHECK("non-zero alternate setting is rejected",
          !patriot63_parse_active_interface(descriptor, sizeof(descriptor), &info));

    make_active_interface(descriptor, 0);
    CHECK("interface with no endpoints is rejected",
          !patriot63_parse_active_interface(descriptor, sizeof(descriptor), &info));

    make_active_interface(descriptor, 1);
    descriptor[5] = 3;
    CHECK("wrong interface class is rejected",
          !patriot63_parse_active_interface(descriptor, sizeof(descriptor), &info));

    make_active_interface(descriptor, 1);
    descriptor[6] = 1;
    CHECK("wrong interface subclass is rejected",
          !patriot63_parse_active_interface(descriptor, sizeof(descriptor), &info));

    make_active_interface(descriptor, 1);
    descriptor[7] = 0;
    CHECK("wrong interface protocol is rejected",
          !patriot63_parse_active_interface(descriptor, sizeof(descriptor), &info));

    make_active_interface(descriptor, 1);
    CHECK("short interface descriptor is rejected",
          !patriot63_parse_active_interface(descriptor, 8, &info));
}

static void test_interrupt_in_endpoint(void)
{
    uint8_t descriptors[17];
    patriot63_interrupt_endpoint endpoint;

    /* Skip a class-specific descriptor and an OUT endpoint before the IN endpoint. */
    descriptors[0] = 3;
    descriptors[1] = 0x24;
    descriptors[2] = 0x10;
    make_endpoint(&descriptors[3], 0x01, 0x03, 32);
    make_endpoint(&descriptors[10], 0x81, 0x03, 32);

    CHECK("valid interrupt-IN endpoint is found",
          patriot63_find_interrupt_in_endpoint(descriptors, sizeof(descriptors), 2, &endpoint));
    CHECK("interrupt-IN endpoint address is returned", endpoint.address == 0x81);
    CHECK("interrupt-IN endpoint packet capacity is returned", endpoint.max_packet_size == 32);

    CHECK("mismatched interface endpoint count is rejected",
          !patriot63_find_interrupt_in_endpoint(descriptors, sizeof(descriptors), 1, &endpoint));

    make_endpoint(&descriptors[0], 0x01, 0x03, 32);
    CHECK("OUT-only endpoint is rejected",
          !patriot63_find_interrupt_in_endpoint(descriptors, 7, 1, &endpoint));

    make_endpoint(&descriptors[0], 0x81, 0x02, 32);
    CHECK("bulk-IN endpoint is rejected",
          !patriot63_find_interrupt_in_endpoint(descriptors, 7, 1, &endpoint));

    make_endpoint(&descriptors[0], 0x81, 0x03, 19);
    CHECK("undersized endpoint is rejected",
          !patriot63_find_interrupt_in_endpoint(descriptors, 7, 1, &endpoint));

    make_endpoint(&descriptors[0], 0x81, 0x03, 65);
    CHECK("oversized endpoint is rejected",
          !patriot63_find_interrupt_in_endpoint(descriptors, 7, 1, &endpoint));

    make_endpoint(&descriptors[0], 0x81, 0x03, 32);
    descriptors[5] = 1;
    CHECK("endpoint with non-zero high packet-size byte is rejected",
          !patriot63_find_interrupt_in_endpoint(descriptors, 7, 1, &endpoint));

    make_endpoint(&descriptors[0], 0x80, 0x03, 32);
    CHECK("endpoint zero is rejected",
          !patriot63_find_interrupt_in_endpoint(descriptors, 7, 1, &endpoint));

    make_endpoint(&descriptors[0], 0x81, 0x03, 32);
    descriptors[0] = 6;
    CHECK("malformed endpoint descriptor length is rejected",
          !patriot63_find_interrupt_in_endpoint(descriptors, 7, 1, &endpoint));

    make_endpoint(&descriptors[0], 0x81, 0x03, 32);
    CHECK("truncated endpoint descriptor is rejected",
          !patriot63_find_interrupt_in_endpoint(descriptors, 6, 1, &endpoint));

    make_endpoint(&descriptors[0], 0x81, 0x03, 32);
    make_endpoint(&descriptors[7], 0x82, 0x03, 32);
    CHECK("ambiguous multiple interrupt-IN endpoints are rejected",
          !patriot63_find_interrupt_in_endpoint(descriptors, 14, 2, &endpoint));

    CHECK("null endpoint output is rejected",
          !patriot63_find_interrupt_in_endpoint(descriptors, 7, 1, NULL));
}

static void test_active_receiver_combination(void)
{
    uint8_t device[18];
    uint8_t interface_descriptor[9];
    uint8_t endpoints[7];
    patriot63_device_identity identity;
    patriot63_interface_info interface_info;
    patriot63_interrupt_endpoint endpoint;

    make_device_descriptor(device, PATRIOT63_PRODUCT_ACTIVE);
    make_active_interface(interface_descriptor, 1);
    make_endpoint(endpoints, 0x81, 0x03, 32);

    CHECK("active receiver with matching interface and endpoint validates",
          patriot63_validate_active_receiver(
              device, sizeof(device),
              interface_descriptor, sizeof(interface_descriptor),
              endpoints, sizeof(endpoints),
              &identity, &interface_info, &endpoint));
    CHECK("validated receiver has active state", identity.state == PATRIOT63_DEVICE_ACTIVE);
    CHECK("validated interface is interface zero", interface_info.interface_number == 0);
    CHECK("validated endpoint is interrupt-IN", endpoint.address == 0x81);

    make_device_descriptor(device, PATRIOT63_PRODUCT_IDLE);
    CHECK("idle identity is not accepted as active input",
          !patriot63_validate_active_receiver(
              device, sizeof(device),
              interface_descriptor, sizeof(interface_descriptor),
              endpoints, sizeof(endpoints),
              &identity, &interface_info, &endpoint));
}

static void test_report_parser(void)
{
    uint8_t packet[24] = { 0 };
    patriot63_report report;

    packet[0] = 0;
    packet[1] = PATRIOT63_REPORT_MIN_LENGTH;
    set_le16(&packet[2], UINT16_C(0x1009));
    packet[4] = 0x7F;
    packet[5] = 0xFF;
    set_le16(&packet[6], (uint16_t)(int16_t)-1234);
    set_le16(&packet[8], (uint16_t)2345);
    set_le16(&packet[10], UINT16_C(0x8000));
    set_le16(&packet[12], UINT16_C(0x7FFF));

    CHECK("20-byte XInput report is parsed",
          patriot63_parse_report(packet, 20, 32, &report));
    CHECK("report buttons are decoded", report.buttons == UINT16_C(0x1009));
    CHECK("left trigger is decoded", report.left_trigger == 0x7F);
    CHECK("right trigger is decoded", report.right_trigger == 0xFF);
    CHECK("negative left X axis is decoded", report.left_x == -1234);
    CHECK("positive left Y axis is decoded", report.left_y == 2345);
    CHECK("minimum signed right X axis is decoded", report.right_x == INT16_MIN);
    CHECK("maximum signed right Y axis is decoded", report.right_y == INT16_MAX);

    CHECK("reference-accepted padded report is parsed",
          patriot63_parse_report(packet, sizeof(packet), 32, &report));
    CHECK("report shorter than 20 bytes is rejected",
          !patriot63_parse_report(packet, 19, 32, &report));
    CHECK("report longer than endpoint capacity is rejected",
          !patriot63_parse_report(packet, sizeof(packet), 20, &report));
    CHECK("endpoint capacity below 20 is rejected",
          !patriot63_parse_report(packet, 20, 19, &report));
    CHECK("endpoint capacity above 64 is rejected",
          !patriot63_parse_report(packet, 20, 65, &report));

    packet[0] = 1;
    CHECK("unexpected report prefix is rejected",
          !patriot63_parse_report(packet, 20, 32, &report));
    packet[0] = 0;
    packet[1] = 19;
    CHECK("unexpected report length byte is rejected",
          !patriot63_parse_report(packet, 20, 32, &report));
    CHECK("null report output is rejected",
          !patriot63_parse_report(packet, 20, 32, NULL));
}

static bool settings_are_defaults(const patriot63_settings *settings)
{
    return settings->controller_mode == 0 &&
           settings->timeout_preset == 0 &&
           settings->logging_enabled &&
           !settings->tv_uhd &&
           settings->boot_display == 0 &&
           !settings->auto_switch;
}

static void test_settings_parser(void)
{
    uint8_t data[PATRIOT63_CONFIG_LENGTH] = { 'P', 60, 6, 5, 1, 1, 3, 1 };
    patriot63_settings settings;

    patriot63_settings_set_defaults(&settings);
    CHECK("default controller mode is disabled", settings.controller_mode == 0);
    CHECK("default timeout leaves refind.conf unchanged", settings.timeout_preset == 0);
    CHECK("default logging is enabled", settings.logging_enabled);
    CHECK("default UHD preference is disabled", !settings.tv_uhd);
    CHECK("default display is firmware-selected", settings.boot_display == 0);
    CHECK("default automatic display switch is disabled", !settings.auto_switch);

    CHECK("valid eight-byte settings file is parsed",
          patriot63_parse_settings(data, sizeof(data), &settings));
    CHECK("controller mode F6 is decoded", settings.controller_mode == 6);
    CHECK("60-second timeout preset is decoded", settings.timeout_preset == 5);
    CHECK("logging flag is decoded", settings.logging_enabled);
    CHECK("UHD flag is decoded", settings.tv_uhd);
    CHECK("HDMI UHD boot display is decoded", settings.boot_display == 3);
    CHECK("automatic display switch flag is decoded", settings.auto_switch);

    patriot63_settings_set_defaults(&settings);
    CHECK("short settings file is rejected", 
          !patriot63_parse_settings(data, sizeof(data) - 1, &settings));
    CHECK("short settings file restores defaults", settings_are_defaults(&settings));

    CHECK("oversized settings file is rejected",
          !patriot63_parse_settings(data, sizeof(data) + 1, &settings));
    CHECK("oversized settings file restores defaults", settings_are_defaults(&settings));

    data[1] = 61;
    CHECK("unknown settings version is rejected",
          !patriot63_parse_settings(data, sizeof(data), &settings));
    CHECK("unknown version restores defaults", settings_are_defaults(&settings));
    data[1] = PATRIOT63_CONFIG_VERSION;

    data[2] = 7;
    CHECK("controller mode above F6 is rejected",
          !patriot63_parse_settings(data, sizeof(data), &settings));
    CHECK("invalid controller mode restores defaults", settings_are_defaults(&settings));
    data[2] = 6;

    data[3] = 6;
    CHECK("timeout preset above 60 seconds is rejected",
          !patriot63_parse_settings(data, sizeof(data), &settings));
    CHECK("invalid timeout restores defaults", settings_are_defaults(&settings));
    data[3] = 5;

    data[4] = 2;
    CHECK("non-boolean logging value is rejected",
          !patriot63_parse_settings(data, sizeof(data), &settings));
    CHECK("invalid logging flag restores defaults", settings_are_defaults(&settings));
    data[4] = 1;

    data[5] = 2;
    CHECK("non-boolean UHD value is rejected",
          !patriot63_parse_settings(data, sizeof(data), &settings));
    CHECK("invalid UHD flag restores defaults", settings_are_defaults(&settings));
    data[5] = 1;

    data[6] = 4;
    CHECK("boot display above HDMI UHD is rejected",
          !patriot63_parse_settings(data, sizeof(data), &settings));
    CHECK("invalid boot display restores defaults", settings_are_defaults(&settings));
    data[6] = 3;

    data[7] = 2;
    CHECK("non-boolean auto-switch value is rejected",
          !patriot63_parse_settings(data, sizeof(data), &settings));
    CHECK("invalid auto-switch flag restores defaults", settings_are_defaults(&settings));

    CHECK("null settings data is rejected",
          !patriot63_parse_settings(NULL, sizeof(data), &settings));
    CHECK("null settings data restores defaults", settings_are_defaults(&settings));
    CHECK("null settings output is rejected",
          !patriot63_parse_settings(data, sizeof(data), NULL));
    CHECK("null defaults output is safe", (patriot63_settings_set_defaults(NULL), true));
}

static void test_button_mapping(void)
{
    static const struct {
        uint16_t buttons;
        patriot63_menu_input expected;
    } cases[] = {
        { PATRIOT63_BUTTON_DPAD_UP, PATRIOT63_INPUT_UP },
        { PATRIOT63_BUTTON_DPAD_DOWN, PATRIOT63_INPUT_DOWN },
        { PATRIOT63_BUTTON_DPAD_LEFT, PATRIOT63_INPUT_LEFT },
        { PATRIOT63_BUTTON_DPAD_RIGHT, PATRIOT63_INPUT_RIGHT },
        { PATRIOT63_BUTTON_A, PATRIOT63_INPUT_ENTER },
        { PATRIOT63_BUTTON_B, PATRIOT63_INPUT_ESCAPE },
        { PATRIOT63_BUTTON_X, PATRIOT63_INPUT_DISPLAY_TOGGLE },
        { PATRIOT63_BUTTON_Y, PATRIOT63_INPUT_ESCAPE }
    };
    patriot63_input_mapper mapper;
    size_t index;

    patriot63_input_mapper_reset(&mapper);
    for (index = 0; index < sizeof(cases) / sizeof(cases[0]); ++index) {
        const patriot63_report report = make_report(cases[index].buttons, 0, 0);
        patriot63_input_mapper_reset(&mapper);
        CHECK("controller button maps to the expected menu action",
              patriot63_map_report(&mapper, &report) == cases[index].expected);
    }

    patriot63_input_mapper_reset(&mapper);
    {
        const patriot63_report combined = make_report(
            (uint16_t)(PATRIOT63_BUTTON_X | PATRIOT63_BUTTON_Y |
                       PATRIOT63_BUTTON_DPAD_UP | PATRIOT63_BUTTON_A), 0, 0);
        CHECK("reference priority selects X before other buttons",
              patriot63_map_report(&mapper, &combined) == PATRIOT63_INPUT_DISPLAY_TOGGLE);
    }
}

static void test_button_edges(void)
{
    patriot63_input_mapper mapper;
    const patriot63_report pressed = make_report(PATRIOT63_BUTTON_A, 0, 0);
    const patriot63_report neutral = make_report(0, 0, 0);

    patriot63_input_mapper_reset(&mapper);
    CHECK("first A press emits Enter",
          patriot63_map_report(&mapper, &pressed) == PATRIOT63_INPUT_ENTER);
    CHECK("held A does not repeat without release",
          patriot63_map_report(&mapper, &pressed) == PATRIOT63_INPUT_NONE);
    CHECK("release packet emits no action",
          patriot63_map_report(&mapper, &neutral) == PATRIOT63_INPUT_NONE);
    CHECK("A press after release emits Enter again",
          patriot63_map_report(&mapper, &pressed) == PATRIOT63_INPUT_ENTER);
}

static void test_left_stick_mapping(void)
{
    static const struct {
        int16_t x;
        int16_t y;
        patriot63_menu_input expected;
    } cases[] = {
        { 16000, 0, PATRIOT63_INPUT_RIGHT },
        { -16000, 0, PATRIOT63_INPUT_LEFT },
        { 0, 16000, PATRIOT63_INPUT_UP },
        { 0, -16000, PATRIOT63_INPUT_DOWN },
        { INT16_MIN, 0, PATRIOT63_INPUT_LEFT }
    };
    patriot63_input_mapper mapper;
    patriot63_report report;
    size_t index;

    for (index = 0; index < sizeof(cases) / sizeof(cases[0]); ++index) {
        patriot63_input_mapper_reset(&mapper);
        report = make_report(0, 0, 0);
        CHECK("neutral packet arms left stick", 
              patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_NONE);
        report = make_report(0, cases[index].x, cases[index].y);
        CHECK("left stick direction maps to menu action",
              patriot63_map_report(&mapper, &report) == cases[index].expected);
    }

    patriot63_input_mapper_reset(&mapper);
    report = make_report(0, 8500, 0);
    CHECK("dead-zone boundary is inclusive",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_NONE);
    report = make_report(0, 15499, 0);
    CHECK("values below activation threshold do not emit",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_NONE);
    report = make_report(0, 15500, 0);
    CHECK("activation threshold boundary emits",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_RIGHT);

    patriot63_input_mapper_reset(&mapper);
    report = make_report(0, 0, 0);
    (void)patriot63_map_report(&mapper, &report);
    report = make_report(0, 16000, 16000);
    CHECK("equal-magnitude axes prefer horizontal direction",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_RIGHT);
}

static void test_stick_rearm_and_dpad_priority(void)
{
    patriot63_input_mapper mapper;
    patriot63_report report;

    patriot63_input_mapper_reset(&mapper);
    report = make_report(0, 0, 0);
    (void)patriot63_map_report(&mapper, &report);
    report = make_report(0, 16000, 0);
    CHECK("first stick gesture emits once",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_RIGHT);
    report = make_report(0, 20000, 0);
    CHECK("held stick gesture does not repeat",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_NONE);
    report = make_report(0, 0, 0);
    CHECK("neutral packet re-arms stick without input",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_NONE);
    report = make_report(0, 16000, 0);
    CHECK("stick can emit again after neutral re-arm",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_RIGHT);

    patriot63_input_mapper_reset(&mapper);
    report = make_report(0, 0, 0);
    (void)patriot63_map_report(&mapper, &report);
    report = make_report(PATRIOT63_BUTTON_DPAD_UP, 0, 0);
    CHECK("physical D-pad action takes priority",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_UP);
    report = make_report(0, 20000, 0);
    CHECK("D-pad input disarms stick until neutral",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_NONE);
    report = make_report(0, 0, 0);
    (void)patriot63_map_report(&mapper, &report);
    report = make_report(0, 20000, 0);
    CHECK("stick works again after neutral after D-pad input",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_RIGHT);
}

static void test_reset_and_null_safety(void)
{
    patriot63_input_mapper mapper;
    patriot63_report report;

    patriot63_input_mapper_reset(&mapper);
    report = make_report(0, 0, 0);
    (void)patriot63_map_report(&mapper, &report);
    report = make_report(0, 16000, 0);
    CHECK("pre-reset stick gesture emits",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_RIGHT);

    patriot63_input_mapper_reset(&mapper);
    report = make_report(PATRIOT63_BUTTON_A, 16000, 0);
    CHECK("button still maps immediately after reset",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_ENTER);
    report = make_report(0, 16000, 0);
    CHECK("stick remains disarmed after reset",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_NONE);
    report = make_report(0, 0, 0);
    (void)patriot63_map_report(&mapper, &report);
    report = make_report(0, 16000, 0);
    CHECK("stick can re-arm after neutral following reset",
          patriot63_map_report(&mapper, &report) == PATRIOT63_INPUT_RIGHT);

    CHECK("null mapper reset is safe", (patriot63_input_mapper_reset(NULL), true));
    CHECK("null mapper map returns none",
          patriot63_map_report(NULL, &report) == PATRIOT63_INPUT_NONE);
    CHECK("null report map returns none",
          patriot63_map_report(&mapper, NULL) == PATRIOT63_INPUT_NONE);
}

int main(void)
{
    test_device_identity();
    test_active_interface();
    test_interrupt_in_endpoint();
    test_active_receiver_combination();
    test_report_parser();
    test_settings_parser();
    test_button_mapping();
    test_button_edges();
    test_left_stick_mapping();
    test_stick_rearm_and_dpad_priority();
    test_reset_and_null_safety();

    (void)printf("Patriot 6.3 portable firmware tests: %u assertions, %u failures\n",
                 assertion_count, failure_count);
    return failure_count == 0 ? 0 : 1;
}
