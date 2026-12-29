/* SPDX-License-Identifier: GPL-3.0-or-later */
/*
 * Builder-owned UEFI adapter for the portable Patriot 6.3 protocol module.
 *
 * Only synchronous modes F1-F4 are enabled here. The asynchronous F5/F6
 * modes stay disabled until a separately reviewed callback queue/cancel path
 * is integrated. Display switching is not implemented by this adapter.
 */
#ifndef REFIND_BUILDER_PATRIOT63_UEFI_H
#define REFIND_BUILDER_PATRIOT63_UEFI_H

#include "patriot63_runtime.h"

/*
 * Minimal layout-compatible view of EFI_USB_IO_PROTOCOL. The reserved slots
 * preserve method offsets; no unknown method is called.
 */
typedef struct PATRIOT63_USB_IO PATRIOT63_USB_IO;

struct PATRIOT63_USB_IO {
    EFI_STATUS (EFIAPI *ControlTransfer)(
        PATRIOT63_USB_IO *, VOID *, UINT32, UINT32, VOID *, UINTN, UINT32 *);
    VOID *BulkTransfer;
    VOID *AsyncInterruptTransfer;
    EFI_STATUS (EFIAPI *SyncInterruptTransfer)(
        PATRIOT63_USB_IO *, UINT8, VOID *, UINTN *, UINTN, UINT32 *);
    VOID *IsochronousTransfer;
    VOID *AsyncIsochronousTransfer;
    EFI_STATUS (EFIAPI *GetDeviceDescriptor)(PATRIOT63_USB_IO *, VOID *);
    VOID *GetConfigDescriptor;
    EFI_STATUS (EFIAPI *GetInterfaceDescriptor)(PATRIOT63_USB_IO *, VOID *);
    EFI_STATUS (EFIAPI *GetEndpointDescriptor)(PATRIOT63_USB_IO *, UINT8, VOID *);
};

static EFI_GUID Patriot63UsbIoGuid = {
    0x2b2f68d6, 0x0cd2, 0x44cf,
    { 0x8e, 0x8b, 0xbb, 0xa2, 0x0b, 0x1b, 0x5b, 0x75 }
};

static patriot63_settings Patriot63Settings;
static patriot63_input_mapper Patriot63Mapper;
static EFI_HANDLE Patriot63Handle;
static PATRIOT63_USB_IO *Patriot63Usb;
static UINT8 Patriot63EndpointAddress;
static UINTN Patriot63EndpointCapacity;
static UINTN Patriot63RetryTicks;
static BOOLEAN Patriot63WaitingForNeutral;
static BOOLEAN Patriot63Initialised;

static VOID Patriot63ResetConnection(VOID)
{
    Patriot63Handle = NULL;
    Patriot63Usb = NULL;
    Patriot63EndpointAddress = 0;
    Patriot63EndpointCapacity = 0;
    Patriot63RetryTicks = 0;
    Patriot63WaitingForNeutral = TRUE;
    patriot63_input_mapper_reset(&Patriot63Mapper);
}

static BOOLEAN Patriot63LoadSettings(VOID)
{
    EFI_FILE_PROTOCOL *file = NULL;
    EFI_STATUS status;
    UINT8 bytes[PATRIOT63_CONFIG_LENGTH + 1];
    UINTN size = sizeof(bytes);

    patriot63_settings_set_defaults(&Patriot63Settings);

    if (SelfDir == NULL) {
        return FALSE;
    }

    status = uefi_call_wrapper(
        SelfDir->Open, 5, SelfDir, &file, L"patriot63.cfg", EFI_FILE_MODE_READ, 0);
    if (EFI_ERROR(status) || file == NULL) {
        return FALSE;
    }

    status = uefi_call_wrapper(file->Read, 3, file, &size, bytes);
    uefi_call_wrapper(file->Close, 1, file);

    if (EFI_ERROR(status) ||
        size != PATRIOT63_CONFIG_LENGTH ||
        !patriot63_parse_settings(bytes, size, &Patriot63Settings)) {
        patriot63_settings_set_defaults(&Patriot63Settings);
        return FALSE;
    }

    /* F5/F6 need async callback queueing and cancellation, not sync fallback. */
    if (Patriot63Settings.controller_mode > 4) {
        Patriot63Settings.controller_mode = 0;
        return FALSE;
    }

    return Patriot63Settings.controller_mode != 0;
}

static BOOLEAN Patriot63ReadCandidate(
    EFI_HANDLE handle,
    PATRIOT63_USB_IO **usb_out,
    patriot63_interrupt_endpoint *endpoint_out)
{
    PATRIOT63_USB_IO *usb = NULL;
    UINT8 device_descriptor[18];
    UINT8 interface_descriptor[9];
    UINT8 endpoint_descriptors[32 * 7];
    patriot63_device_identity identity;
    patriot63_interface_info interface_info;
    patriot63_interrupt_endpoint endpoint;
    EFI_STATUS status;
    UINTN index;

    if (usb_out == NULL || endpoint_out == NULL) {
        return FALSE;
    }

    *usb_out = NULL;
    endpoint_out->address = 0;
    endpoint_out->max_packet_size = 0;

    status = uefi_call_wrapper(
        BS->HandleProtocol, 3, handle, &Patriot63UsbIoGuid, (VOID **)&usb);
    if (EFI_ERROR(status) || usb == NULL ||
        usb->GetDeviceDescriptor == NULL ||
        usb->GetInterfaceDescriptor == NULL ||
        usb->GetEndpointDescriptor == NULL) {
        return FALSE;
    }

    status = uefi_call_wrapper(
        usb->GetDeviceDescriptor, 2, usb, device_descriptor);
    if (EFI_ERROR(status) ||
        !patriot63_parse_device_descriptor(
            device_descriptor, sizeof(device_descriptor), &identity) ||
        identity.state != PATRIOT63_DEVICE_ACTIVE) {
        return FALSE;
    }

    status = uefi_call_wrapper(
        usb->GetInterfaceDescriptor, 2, usb, interface_descriptor);
    if (EFI_ERROR(status) ||
        !patriot63_parse_active_interface(
            interface_descriptor, sizeof(interface_descriptor), &interface_info) ||
        interface_info.endpoint_count > 32) {
        return FALSE;
    }

    for (index = 0; index < interface_info.endpoint_count; ++index) {
        status = uefi_call_wrapper(
            usb->GetEndpointDescriptor,
            3,
            usb,
            (UINT8)index,
            &endpoint_descriptors[index * 7]);
        if (EFI_ERROR(status)) {
            return FALSE;
        }
    }

    if (!patriot63_validate_active_receiver(
            device_descriptor, sizeof(device_descriptor),
            interface_descriptor, sizeof(interface_descriptor),
            endpoint_descriptors, (UINTN)interface_info.endpoint_count * 7,
            &identity, &interface_info, &endpoint)) {
        return FALSE;
    }

    *usb_out = usb;
    *endpoint_out = endpoint;
    return TRUE;
}

static BOOLEAN Patriot63Discover(VOID)
{
    EFI_HANDLE *handles = NULL;
    UINTN handle_count = 0;
    UINTN index;
    UINTN matches = 0;
    EFI_STATUS status;
    EFI_HANDLE selected_handle = NULL;
    PATRIOT63_USB_IO *selected_usb = NULL;
    patriot63_interrupt_endpoint selected_endpoint = { 0, 0 };

    status = uefi_call_wrapper(
        BS->LocateHandleBuffer,
        5,
        ByProtocol,
        &Patriot63UsbIoGuid,
        NULL,
        &handle_count,
        &handles);
    if (EFI_ERROR(status) || handles == NULL || handle_count == 0) {
        Patriot63RetryTicks = 25;
        return FALSE;
    }

    for (index = 0; index < handle_count; ++index) {
        PATRIOT63_USB_IO *candidate_usb = NULL;
        patriot63_interrupt_endpoint candidate_endpoint;

        if (Patriot63ReadCandidate(handles[index], &candidate_usb, &candidate_endpoint)) {
            ++matches;
            selected_handle = handles[index];
            selected_usb = candidate_usb;
            selected_endpoint = candidate_endpoint;
        }
    }

    uefi_call_wrapper(BS->FreePool, 1, handles);

    /* Do not guess when multiple active receivers match the same identity. */
    if (matches != 1 || selected_handle == NULL || selected_usb == NULL) {
        Patriot63ResetConnection();
        Patriot63RetryTicks = 25;
        return FALSE;
    }

    {
        UINT8 request[8] = { 0xC1, 0x01, 0x00, 0x01, 0x00, 0x00, 0x14, 0x00 };
        UINT8 response[PATRIOT63_REPORT_MIN_LENGTH];
        UINT32 transfer_result = 0xffffffff;
        EFI_STATUS transfer_status;

        if (selected_usb->ControlTransfer == NULL) {
            Patriot63ResetConnection();
            Patriot63RetryTicks = 25;
            return FALSE;
        }

        transfer_status = uefi_call_wrapper(
            selected_usb->ControlTransfer,
            7,
            selected_usb,
            request,
            0,
            25,
            response,
            sizeof(response),
            &transfer_result);

        if (EFI_ERROR(transfer_status) || transfer_result != 0) {
            Patriot63ResetConnection();
            Patriot63RetryTicks = 25;
            return FALSE;
        }
    }

    Patriot63Handle = selected_handle;
    Patriot63Usb = selected_usb;
    Patriot63EndpointAddress = selected_endpoint.address;
    Patriot63EndpointCapacity = selected_endpoint.max_packet_size;
    Patriot63RetryTicks = 0;
    Patriot63WaitingForNeutral = TRUE;
    patriot63_input_mapper_reset(&Patriot63Mapper);
    return TRUE;
}

static BOOLEAN Patriot63IsConnected(VOID)
{
    PATRIOT63_USB_IO *current_usb = NULL;
    UINT8 descriptor[18];
    patriot63_device_identity identity;
    EFI_STATUS status;

    if (Patriot63Handle == NULL || Patriot63Usb == NULL) {
        return FALSE;
    }

    status = uefi_call_wrapper(
        BS->HandleProtocol,
        3,
        Patriot63Handle,
        &Patriot63UsbIoGuid,
        (VOID **)&current_usb);
    if (EFI_ERROR(status) || current_usb == NULL ||
        current_usb != Patriot63Usb ||
        current_usb->GetDeviceDescriptor == NULL) {
        return FALSE;
    }

    status = uefi_call_wrapper(
        current_usb->GetDeviceDescriptor, 2, current_usb, descriptor);
    return !EFI_ERROR(status) &&
        patriot63_parse_device_descriptor(descriptor, sizeof(descriptor), &identity) &&
        identity.state == PATRIOT63_DEVICE_ACTIVE;
}

static BOOLEAN Patriot63ToKey(
    patriot63_menu_input input,
    EFI_INPUT_KEY *key)
{
    if (key == NULL) {
        return FALSE;
    }

    key->ScanCode = 0;
    key->UnicodeChar = 0;

    switch (input) {
        case PATRIOT63_INPUT_UP:
            key->ScanCode = SCAN_UP;
            return TRUE;
        case PATRIOT63_INPUT_DOWN:
            key->ScanCode = SCAN_DOWN;
            return TRUE;
        case PATRIOT63_INPUT_LEFT:
            key->ScanCode = SCAN_LEFT;
            return TRUE;
        case PATRIOT63_INPUT_RIGHT:
            key->ScanCode = SCAN_RIGHT;
            return TRUE;
        case PATRIOT63_INPUT_ENTER:
            key->UnicodeChar = CHAR_CARRIAGE_RETURN;
            return TRUE;
        case PATRIOT63_INPUT_ESCAPE:
            key->ScanCode = SCAN_ESC;
            return TRUE;
        case PATRIOT63_INPUT_DISPLAY_TOGGLE:
        case PATRIOT63_INPUT_NONE:
        default:
            return FALSE;
    }
}

static BOOLEAN Patriot63Begin(VOID)
{
    Patriot63Initialised = Patriot63LoadSettings();
    Patriot63ResetConnection();
    return Patriot63Initialised;
}

static BOOLEAN Patriot63Enabled(VOID)
{
    return Patriot63Initialised &&
        Patriot63Settings.controller_mode >= 1 &&
        Patriot63Settings.controller_mode <= 4;
}

static BOOLEAN Patriot63Poll(EFI_INPUT_KEY *key)
{
    UINT8 packet[PATRIOT63_ENDPOINT_MAX_CAPACITY];
    UINTN packet_length;
    UINT32 transfer_result = 0;
    EFI_STATUS transfer_status;
    patriot63_report report;
    patriot63_menu_input input;

    if (!Patriot63Enabled() || key == NULL) {
        return FALSE;
    }

    if (Patriot63Usb == NULL) {
        if (Patriot63RetryTicks > 0) {
            --Patriot63RetryTicks;
            return FALSE;
        }

        /* Retry discovery at approximately 2 Hz at a 20 ms menu tick. */
        Patriot63RetryTicks = 25;
        (VOID)Patriot63Discover();
        return FALSE;
    }

    if (!Patriot63IsConnected()) {
        Patriot63ResetConnection();
        Patriot63RetryTicks = 25;
        return FALSE;
    }

    if (Patriot63Usb->SyncInterruptTransfer == NULL) {
        Patriot63ResetConnection();
        Patriot63RetryTicks = 25;
        return FALSE;
    }

    packet_length = Patriot63EndpointCapacity;
    {
        static const UINTN poll_timeouts[5] = { 0, 3, 3, 25, 100 };
        transfer_status = uefi_call_wrapper(
            Patriot63Usb->SyncInterruptTransfer,
            6,
            Patriot63Usb,
            Patriot63EndpointAddress,
            packet,
            &packet_length,
            poll_timeouts[Patriot63Settings.controller_mode],
            &transfer_result);
    }

    if (EFI_ERROR(transfer_status) || transfer_result != 0 ||
        !patriot63_parse_report(
            packet,
            packet_length,
            Patriot63EndpointCapacity,
            &report)) {
        return FALSE;
    }

    if (Patriot63WaitingForNeutral) {
        const INT32 axis_x = report.left_x < 0 ? -(INT32)report.left_x : (INT32)report.left_x;
        const INT32 axis_y = report.left_y < 0 ? -(INT32)report.left_y : (INT32)report.left_y;

        if (report.buttons != 0 ||
            axis_x > PATRIOT63_STICK_DEAD_ZONE ||
            axis_y > PATRIOT63_STICK_DEAD_ZONE) {
            return FALSE;
        }

        Patriot63WaitingForNeutral = FALSE;
    }

    input = patriot63_map_report(&Patriot63Mapper, &report);
    return Patriot63ToKey(input, key);
}

static VOID Patriot63End(VOID)
{
    Patriot63ResetConnection();
    patriot63_settings_set_defaults(&Patriot63Settings);
    Patriot63Initialised = FALSE;
}

#endif /* REFIND_BUILDER_PATRIOT63_UEFI_H */
