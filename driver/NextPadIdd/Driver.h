#pragma once

#include <windows.h>
#include <wdf.h>
#include <iddcx.h>

// NEXTPAD Indirect Display Driver (UMDF 2.0 / IddCx)
// Isolates virtual monitor enumeration from kernel space per SRS Section 11.

struct NextPadDisplayMode
{
    DWORD Width;
    DWORD Height;
    DWORD VSyncHz;
};

static const NextPadDisplayMode kSupportedModes[] = {
    { 1920, 1080, 60 },
    { 1920, 1080, 90 },
    { 1920, 1080, 120 },
    { 2560, 1440, 60 },
    { 2560, 1440, 120 },
    { 2560, 1600, 60 },
    { 2560, 1600, 120 }
};

struct NextPadAdapterContext
{
    WDFDEVICE WdfDevice;
    IDDCX_ADAPTER Adapter;
    IDDCX_MONITOR Monitor;
};

WDF_DECLARE_CONTEXT_TYPE_WITH_NAME(NextPadAdapterContext, GetNextPadAdapterContext);

extern "C" DRIVER_INITIALIZE DriverEntry;
EVT_WDF_DRIVER_DEVICE_ADD NextPadDeviceAdd;
EVT_IDD_CX_ADAPTER_INIT_FINISHED NextPadAdapterInitFinished;
EVT_IDD_CX_MONITOR_GET_DEFAULT_DESCRIPTION_MODES NextPadMonitorGetDefaultModes;
EVT_IDD_CX_MONITOR_QUERY_TARGET_MODES NextPadMonitorQueryTargetModes;
