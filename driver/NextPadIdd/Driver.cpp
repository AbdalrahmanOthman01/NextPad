#include "Driver.h"

static void FillSignalInfo(DISPLAYCONFIG_VIDEO_SIGNAL_INFO& signalInfo, DWORD width, DWORD height, DWORD hz)
{
    signalInfo.totalSize.cx = width;
    signalInfo.totalSize.cy = height;
    signalInfo.activeSize.cx = width;
    signalInfo.activeSize.cy = height;
    signalInfo.AdditionalSignalInfo.vSyncFreqDivider = 0;
    signalInfo.AdditionalSignalInfo.videoStandard = 255;
    signalInfo.vSyncFreq.Numerator = hz;
    signalInfo.vSyncFreq.Denominator = 1;
    signalInfo.hSyncFreq.Numerator = hz * height;
    signalInfo.hSyncFreq.Denominator = 1;
    signalInfo.pixelRate = static_cast<UINT64>(hz) * width * height;
    signalInfo.scanLineOrdering = DISPLAYCONFIG_SCANLINE_ORDERING_PROGRESSIVE;
}

extern "C" NTSTATUS DriverEntry(
    _In_ PDRIVER_OBJECT DriverObject,
    _In_ PUNICODE_STRING RegistryPath)
{
    WDF_DRIVER_CONFIG config;
    WDF_DRIVER_CONFIG_INIT(&config, NextPadDeviceAdd);
    return WdfDriverCreate(DriverObject, RegistryPath, WDF_NO_OBJECT_ATTRIBUTES, &config, WDF_NO_HANDLE);
}

NTSTATUS NextPadDeviceAdd(
    _In_ WDFDRIVER Driver,
    _Inout_ PWDFDEVICE_INIT DeviceInit)
{
    UNREFERENCED_PARAMETER(Driver);

    IDD_CX_CLIENT_CONFIG iddConfig;
    IDD_CX_CLIENT_CONFIG_INIT(&iddConfig);
    iddConfig.EvtIddCxAdapterInitFinished = NextPadAdapterInitFinished;
    iddConfig.EvtIddCxMonitorGetDefaultDescriptionModes = NextPadMonitorGetDefaultModes;
    iddConfig.EvtIddCxMonitorQueryTargetModes = NextPadMonitorQueryTargetModes;

    NTSTATUS status = IddCxDeviceInitConfig(DeviceInit, &iddConfig);
    if (!NT_SUCCESS(status)) return status;

    WDF_OBJECT_ATTRIBUTES attrs;
    WDF_OBJECT_ATTRIBUTES_INIT_CONTEXT_TYPE(&attrs, NextPadAdapterContext);

    WDFDEVICE device = nullptr;
    status = WdfDeviceCreate(&DeviceInit, &attrs, &device);
    if (!NT_SUCCESS(status)) return status;

    status = IddCxDeviceInitialize(device);
    if (!NT_SUCCESS(status)) return status;

    auto* ctx = GetNextPadAdapterContext(device);
    ctx->WdfDevice = device;

    IDDCX_ADAPTER_CAPS adapterCaps = {};
    adapterCaps.Size = sizeof(adapterCaps);
    adapterCaps.MaxMonitorsSupported = 1;
    adapterCaps.EndPointDiagnostics.Size = sizeof(adapterCaps.EndPointDiagnostics);
    adapterCaps.EndPointDiagnostics.TransmissionType = IDDCX_TRANSMISSION_TYPE_WIRED_OTHER;
    adapterCaps.EndPointDiagnostics.TransportType = IDDCX_TRANSPORT_TYPE_USB;
    adapterCaps.EndPointDiagnostics.pEndPointFriendlyName = L"NEXTPAD Virtual Display";
    adapterCaps.EndPointDiagnostics.pEndPointManufacturerName = L"NEXTPAD";
    adapterCaps.EndPointDiagnostics.pEndPointModelName = L"NEXTPAD-VDD-1";

    IDARG_IN_ADAPTER_INIT adapterInit = {};
    adapterInit.WdfDevice = device;
    adapterInit.pCaps = &adapterCaps;

    IDARG_OUT_ADAPTER_INIT adapterOut = {};
    status = IddCxAdapterInitAsync(&adapterInit, &adapterOut);
    if (NT_SUCCESS(status))
    {
        ctx->Adapter = adapterOut.AdapterObject;
    }
    return status;
}

NTSTATUS NextPadAdapterInitFinished(
    _In_ IDDCX_ADAPTER AdapterObject,
    _In_ const IDARG_IN_ADAPTER_INIT_FINISHED* pInArgs)
{
    if (!NT_SUCCESS(pInArgs->AdapterInitStatus))
        return pInArgs->AdapterInitStatus;

    IDDCX_MONITOR_INFO monInfo = {};
    monInfo.Size = sizeof(monInfo);
    monInfo.MonitorType = DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INDIRECT_WIRED;
    monInfo.ConnectorIndex = 0;
    monInfo.MonitorDescription.Size = sizeof(monInfo.MonitorDescription);
    monInfo.MonitorDescription.Type = IDDCX_MONITOR_DESCRIPTION_TYPE_EDID;
    monInfo.MonitorDescription.DataSize = 0;
    monInfo.MonitorDescription.pData = nullptr;

    IDARG_IN_MONITORCREATE createIn = {};
    createIn.pMonitorInfo = &monInfo;

    IDARG_OUT_MONITORCREATE createOut = {};
    NTSTATUS status = IddCxMonitorCreate(AdapterObject, &createIn, &createOut);
    if (!NT_SUCCESS(status)) return status;

    IDARG_OUT_MONITORARRIVAL arrivalOut = {};
    return IddCxMonitorArrival(createOut.MonitorObject, &arrivalOut);
}

NTSTATUS NextPadMonitorGetDefaultModes(
    _In_ IDDCX_MONITOR MonitorObject,
    _In_ const IDARG_IN_GETDEFAULTDESCRIPTIONMODES* pInArgs,
    _Out_ IDARG_OUT_GETDEFAULTDESCRIPTIONMODES* pOutArgs)
{
    UNREFERENCED_PARAMETER(MonitorObject);
    constexpr UINT count = ARRAYSIZE(kSupportedModes);
    pOutArgs->DefaultMonitorModeBufferOutputCount = count;
    pOutArgs->PreferredMonitorModeIdx = 0;

    if (pInArgs->DefaultMonitorModeBufferInputCount >= count && pInArgs->pDefaultMonitorModes != nullptr)
    {
        for (UINT i = 0; i < count; ++i)
        {
            auto& mode = pInArgs->pDefaultMonitorModes[i];
            mode.Size = sizeof(IDDCX_MONITOR_MODE);
            mode.Origin = IDDCX_MONITOR_MODE_ORIGIN_DRIVER;
            FillSignalInfo(mode.MonitorVideoSignalInfo, kSupportedModes[i].Width, kSupportedModes[i].Height, kSupportedModes[i].VSyncHz);
        }
    }
    return STATUS_SUCCESS;
}

NTSTATUS NextPadMonitorQueryTargetModes(
    _In_ IDDCX_MONITOR MonitorObject,
    _In_ const IDARG_IN_QUERYTARGETMODES* pInArgs,
    _Out_ IDARG_OUT_QUERYTARGETMODES* pOutArgs)
{
    UNREFERENCED_PARAMETER(MonitorObject);
    constexpr UINT count = ARRAYSIZE(kSupportedModes);
    pOutArgs->TargetModeBufferOutputCount = count;

    if (pInArgs->TargetModeBufferInputCount >= count && pInArgs->pTargetModes != nullptr)
    {
        for (UINT i = 0; i < count; ++i)
        {
            auto& target = pInArgs->pTargetModes[i];
            target.Size = sizeof(IDDCX_TARGET_MODE);
            FillSignalInfo(target.targetVideoSignalInfo.targetVideoSignalInfo, kSupportedModes[i].Width, kSupportedModes[i].Height, kSupportedModes[i].VSyncHz);
        }
    }
    return STATUS_SUCCESS;
}
