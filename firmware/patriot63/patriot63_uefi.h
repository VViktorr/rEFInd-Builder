/* SPDX-License-Identifier: GPL-3.0-or-later */
/*
 * Builder-owned UEFI adapter for the portable Patriot 6.3 protocol module.
 *
 * F1-F4 use synchronous interrupt transfers. F5-F6 use a bounded SPSC
 * sample queue filled by the UEFI callback; the callback performs no menu,
 * file or graphics work. Cancellation invalidates generations and waits for
 * in-flight callbacks before queue reuse. Display switching is not implemented.
 */
#ifndef REFIND_BUILDER_PATRIOT63_UEFI_H
#define REFIND_BUILDER_PATRIOT63_UEFI_H

#include "patriot63_runtime.h"

/*
 * Minimal layout-compatible view of EFI_USB_IO_PROTOCOL. The reserved slots
 * preserve method offsets; no unknown method is called.
 */
typedef struct PATRIOT63_USB_IO PATRIOT63_USB_IO;
typedef EFI_STATUS (EFIAPI *PATRIOT63_USB_ASYNC_CALLBACK)(
    VOID *data,
    UINTN data_length,
    VOID *context,
    UINT32 transfer_result);
typedef EFI_STATUS (EFIAPI *PATRIOT63_USB_ASYNC_TRANSFER)(
    PATRIOT63_USB_IO *,
    UINT8,
    BOOLEAN,
    UINTN,
    UINTN,
    PATRIOT63_USB_ASYNC_CALLBACK,
    VOID *);

struct PATRIOT63_USB_IO {
    EFI_STATUS (EFIAPI *ControlTransfer)(
        PATRIOT63_USB_IO *, VOID *, UINT32, UINT32, VOID *, UINTN, UINT32 *);
    VOID *BulkTransfer;
    PATRIOT63_USB_ASYNC_TRANSFER AsyncInterruptTransfer;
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
static BOOLEAN Patriot63HasLedEndpoint;
static UINT8 Patriot63LedEndpointAddress;
static UINTN Patriot63LedEndpointCapacity;
static UINTN Patriot63RetryTicks;
static BOOLEAN Patriot63WaitingForNeutral;
static BOOLEAN Patriot63Initialised;
static BOOLEAN Patriot63AsyncStarted;
static BOOLEAN Patriot63Blocked;
static UINTN Patriot63ConnectionCheckTicks;
static UINT32 Patriot63AsyncGeneration;
static UINT32 Patriot63CallbacksActive;
static UINT32 Patriot63AsyncErrors;
static UINT32 Patriot63DroppedSeen;
static patriot63_async_queue Patriot63AsyncQueue;

static BOOLEAN Patriot63StopAsync(VOID);

static EFI_STATUS EFIAPI Patriot63AsyncOnData(
    VOID *data,
    UINTN data_length,
    VOID *context,
    UINT32 transfer_result)
{
    UINT32 generation = (UINT32)(UINTN)context;

    __atomic_add_fetch(&Patriot63CallbacksActive, 1, __ATOMIC_ACQ_REL);
    if (generation == __atomic_load_n(&Patriot63AsyncGeneration, __ATOMIC_ACQUIRE)) {
        (VOID)patriot63_async_queue_push(
            &Patriot63AsyncQueue,
            generation,
            (const UINT8 *)data,
            data_length,
            transfer_result);
    }
    __atomic_sub_fetch(&Patriot63CallbacksActive, 1, __ATOMIC_RELEASE);
    return EFI_SUCCESS;
}

static BOOLEAN Patriot63StopAsync(VOID)
{
    EFI_STATUS status;
    PATRIOT63_USB_IO *current_usb = NULL;
    UINT32 generation;
    UINTN wait_index;

    if (!Patriot63AsyncStarted) {
        return TRUE;
    }

    /* Invalidate already queued/in-flight callback data before requesting cancellation. */
    generation = __atomic_add_fetch(&Patriot63AsyncGeneration, 1, __ATOMIC_ACQ_REL);
    if (generation == 0) {
        generation = __atomic_add_fetch(&Patriot63AsyncGeneration, 1, __ATOMIC_ACQ_REL);
    }

    if (Patriot63Handle == NULL || Patriot63Usb == NULL) {
        Patriot63Blocked = TRUE;
        return FALSE;
    }

    status = uefi_call_wrapper(
        BS->HandleProtocol,
        3,
        Patriot63Handle,
        &Patriot63UsbIoGuid,
        (VOID **)&current_usb);
    if (EFI_ERROR(status) || current_usb == NULL || current_usb != Patriot63Usb ||
        current_usb->AsyncInterruptTransfer == NULL) {
        Patriot63Blocked = TRUE;
        return FALSE;
    }

    status = uefi_call_wrapper(
        current_usb->AsyncInterruptTransfer,
        7,
        current_usb,
        Patriot63EndpointAddress,
        FALSE,
        0,
        0,
        NULL,
        NULL);
    if (EFI_ERROR(status) && status != EFI_NOT_FOUND) {
        Patriot63Blocked = TRUE;
        return FALSE;
    }

    /* Cancellation must quiesce the callback before the queue is reused. */
    for (wait_index = 0; wait_index < 100; ++wait_index) {
        if (__atomic_load_n(&Patriot63CallbacksActive, __ATOMIC_ACQUIRE) == 0) {
            break;
        }
        (VOID)uefi_call_wrapper(BS->Stall, 1, 1000);
    }

    if (__atomic_load_n(&Patriot63CallbacksActive, __ATOMIC_ACQUIRE) != 0) {
        Patriot63Blocked = TRUE;
        return FALSE;
    }

    patriot63_async_queue_reset(&Patriot63AsyncQueue, generation);
    Patriot63AsyncStarted = FALSE;
    return TRUE;
}

static BOOLEAN Patriot63StartAsync(VOID)
{
    EFI_STATUS status;
    UINT32 generation;
    UINTN polling_interval = 4;

    if (Patriot63Usb == NULL || Patriot63Usb->AsyncInterruptTransfer == NULL ||
        Patriot63Blocked) {
        return FALSE;
    }

    generation = __atomic_add_fetch(&Patriot63AsyncGeneration, 1, __ATOMIC_ACQ_REL);
    if (generation == 0) {
        generation = __atomic_add_fetch(&Patriot63AsyncGeneration, 1, __ATOMIC_ACQ_REL);
    }

    patriot63_async_queue_reset(&Patriot63AsyncQueue, generation);
    Patriot63AsyncErrors = 0;
    Patriot63DroppedSeen = 0;
    Patriot63ConnectionCheckTicks = 25;
    Patriot63AsyncStarted = TRUE;

    status = uefi_call_wrapper(
        Patriot63Usb->AsyncInterruptTransfer,
        7,
        Patriot63Usb,
        Patriot63EndpointAddress,
        TRUE,
        polling_interval,
        Patriot63EndpointCapacity,
        Patriot63AsyncOnData,
        (VOID *)(UINTN)generation);

    if (EFI_ERROR(status)) {
        /* Some firmware may have partially armed the transfer before failing. */
        (VOID)Patriot63StopAsync();
        return FALSE;
    }

    return TRUE;
}

static VOID Patriot63ResetConnection(VOID)
{
    if (Patriot63AsyncStarted && !Patriot63StopAsync()) {
        Patriot63Blocked = TRUE;
        return;
    }

    Patriot63Handle = NULL;
    Patriot63Usb = NULL;
    Patriot63EndpointAddress = 0;
    Patriot63EndpointCapacity = 0;
    Patriot63HasLedEndpoint = FALSE;
    Patriot63LedEndpointAddress = 0;
    Patriot63LedEndpointCapacity = 0;
    Patriot63RetryTicks = 0;
    Patriot63ConnectionCheckTicks = 0;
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

    /* F5/F6 are accepted only by the callback-queued async path. */
    return Patriot63Settings.controller_mode != 0;
}

static BOOLEAN Patriot63ReadCandidate(
    EFI_HANDLE handle,
    PATRIOT63_USB_IO **usb_out,
    patriot63_interrupt_endpoint *endpoint_out,
    patriot63_interrupt_endpoint *led_endpoint_out)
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

    if (usb_out == NULL || endpoint_out == NULL || led_endpoint_out == NULL) {
        return FALSE;
    }

    *usb_out = NULL;
    endpoint_out->address = 0;
    endpoint_out->max_packet_size = 0;
    led_endpoint_out->address = 0;
    led_endpoint_out->max_packet_size = 0;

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
    /* LED output is optional; lack of the reference OUT endpoint does not
       prevent normal XInput input from working. */
    (VOID)patriot63_find_led_interrupt_out_endpoint(
        endpoint_descriptors,
        (UINTN)interface_info.endpoint_count * 7,
        interface_info.endpoint_count,
        led_endpoint_out);
    return TRUE;
}

static VOID Patriot63SendLedFeedback(VOID)
{
    static const UINTN led_modes[] = { 2, 3, 4, 6 };
    static const UINT8 led_report[3] = { 0x01, 0x03, 0x02 };
    UINTN index;
    UINTN report_length = sizeof(led_report);
    UINT32 transfer_result = 0xffffffff;
    EFI_STATUS status;

    if (!Patriot63HasLedEndpoint ||
        Patriot63Usb == NULL ||
        Patriot63Usb->SyncInterruptTransfer == NULL) {
        return;
    }

    for (index = 0; index < sizeof(led_modes) / sizeof(led_modes[0]); ++index) {
        if (Patriot63Settings.controller_mode == led_modes[index]) {
            status = uefi_call_wrapper(
                Patriot63Usb->SyncInterruptTransfer,
                6,
                Patriot63Usb,
                Patriot63LedEndpointAddress,
                (VOID *)led_report,
                &report_length,
                25,
                &transfer_result);
            (VOID)status;
            return;
        }
    }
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
    patriot63_interrupt_endpoint selected_led_endpoint = { 0, 0 };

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
        patriot63_interrupt_endpoint candidate_led_endpoint;

        if (Patriot63ReadCandidate(
                handles[index],
                &candidate_usb,
                &candidate_endpoint,
                &candidate_led_endpoint)) {
            ++matches;
            selected_handle = handles[index];
            selected_usb = candidate_usb;
            selected_endpoint = candidate_endpoint;
            selected_led_endpoint = candidate_led_endpoint;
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
    Patriot63HasLedEndpoint = selected_led_endpoint.address == UINT8_C(0x05) &&
        selected_led_endpoint.max_packet_size >= sizeof(UINT8[3]);
    Patriot63LedEndpointAddress = selected_led_endpoint.address;
    Patriot63LedEndpointCapacity = selected_led_endpoint.max_packet_size;
    Patriot63RetryTicks = 0;
    Patriot63WaitingForNeutral = TRUE;
    Patriot63ConnectionCheckTicks = 25;
    patriot63_input_mapper_reset(&Patriot63Mapper);
    Patriot63SendLedFeedback();

    if (Patriot63Settings.controller_mode >= 5 && !Patriot63StartAsync()) {
        Patriot63ResetConnection();
        Patriot63RetryTicks = 25;
        return FALSE;
    }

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
        Patriot63Settings.controller_mode <= 6 &&
        !Patriot63Blocked;
}

static BOOLEAN Patriot63ProcessReport(
    const UINT8 *packet,
    UINTN packet_length,
    UINT32 transfer_result,
    EFI_INPUT_KEY *key)
{
    patriot63_report report;
    patriot63_menu_input input;

    if (patriot63_transfer_result_is_transient(transfer_result)) {
        return FALSE;
    }

    if (transfer_result != 0 ||
        !patriot63_parse_report(
            packet,
            packet_length,
            Patriot63EndpointCapacity,
            &report)) {
        /* A missing/corrupt sample can hide a button-release edge. */
        patriot63_input_mapper_reset(&Patriot63Mapper);
        Patriot63WaitingForNeutral = TRUE;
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

static BOOLEAN Patriot63PollAsync(EFI_INPUT_KEY *key)
{
    patriot63_async_sample sample;
    BOOLEAN found = FALSE;
    UINT32 dropped;

    dropped = patriot63_async_queue_dropped(&Patriot63AsyncQueue);
    if (dropped > Patriot63DroppedSeen) {
        UINTN discard_count = PATRIOT63_ASYNC_QUEUE_CAPACITY - 1U;

        Patriot63AsyncErrors += dropped - Patriot63DroppedSeen;
        Patriot63DroppedSeen = dropped;

        /* A lost sample may hide a release edge. Drain a bounded batch and require neutral. */
        while (discard_count > 0 &&
               patriot63_async_queue_pop(&Patriot63AsyncQueue, &sample)) {
            --discard_count;
        }
        patriot63_input_mapper_reset(&Patriot63Mapper);
        Patriot63WaitingForNeutral = TRUE;

        if (Patriot63AsyncErrors >= 8) {
            Patriot63ResetConnection();
            Patriot63RetryTicks = 25;
        }
        return FALSE;
    }

    while (!found && patriot63_async_queue_pop(&Patriot63AsyncQueue, &sample)) {
        if (patriot63_transfer_result_is_transient(sample.transfer_result)) {
            continue;
        }

        if (sample.transfer_result != 0) {
            ++Patriot63AsyncErrors;
            patriot63_input_mapper_reset(&Patriot63Mapper);
            Patriot63WaitingForNeutral = TRUE;
            if (Patriot63AsyncErrors >= 8) {
                Patriot63ResetConnection();
                Patriot63RetryTicks = 25;
            }
            return FALSE;
        }

        Patriot63AsyncErrors = 0;
        found = Patriot63ProcessReport(
            sample.data, sample.length, sample.transfer_result, key);
    }

    return found;
}

static BOOLEAN Patriot63Poll(EFI_INPUT_KEY *key)
{
    UINT8 packet[PATRIOT63_ENDPOINT_MAX_CAPACITY];
    UINTN packet_length;
    UINT32 transfer_result = 0;
    EFI_STATUS transfer_status;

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

    if (Patriot63Settings.controller_mode >= 5) {
        if (!Patriot63AsyncStarted) {
            Patriot63ResetConnection();
            Patriot63RetryTicks = 25;
            return FALSE;
        }

        if (Patriot63ConnectionCheckTicks > 0) {
            --Patriot63ConnectionCheckTicks;
        } else {
            Patriot63ConnectionCheckTicks = 25;
            if (!Patriot63IsConnected()) {
                Patriot63ResetConnection();
                Patriot63RetryTicks = 25;
                return FALSE;
            }
        }

        return Patriot63PollAsync(key);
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

    if (EFI_ERROR(transfer_status)) {
        return FALSE;
    }

    return Patriot63ProcessReport(packet, packet_length, transfer_result, key);
}

static VOID Patriot63End(VOID)
{
    Patriot63ResetConnection();
    patriot63_settings_set_defaults(&Patriot63Settings);
    Patriot63Initialised = FALSE;
}

#endif /* REFIND_BUILDER_PATRIOT63_UEFI_H */
