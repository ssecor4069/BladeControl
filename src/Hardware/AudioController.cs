using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using BladeControl.Models;

namespace BladeControl.Hardware
{
    public class AudioController : IDisposable
    {
        private const int CLSCTX_ALL = 23;
        private const int STGM_READWRITE = 2;
        private const uint EVENT_MODIFY_STATE = 0x0002;
        private const ushort VT_I4 = 3;
        private const ushort VT_BOOL = 11;
        private const ushort VT_UI4 = 19;
        private const ushort VT_LPWSTR = 31;
        private const ushort VT_BLOB = 65;

        public enum EndpointApoKind { GenericWindows = 0, RealtekApo = 1, MicrosoftHomeTheater = 2, ThxSpatial = 3 }

        public enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
        public enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(2)] public ushort wReserved1;
            [FieldOffset(4)] public ushort wReserved2;
            [FieldOffset(6)] public ushort wReserved3;
            [FieldOffset(8)] public int lVal;
            [FieldOffset(8)] public short boolVal;
            [FieldOffset(8)] public uint ulVal;
            [FieldOffset(8)] public IntPtr ptrVal;
            [FieldOffset(8)] public uint blobSize;
            [FieldOffset(16)] public IntPtr blobData;
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            int GetCount(out uint cProps);
            int GetAt(uint iProp, out PROPERTYKEY pkey);
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            int SetValue(ref PROPERTYKEY key, ref PROPVARIANT propvar);
            int Commit();
        }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IntPtr ppDevices);
            int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            int OpenPropertyStore(int stgmAccess, out IPropertyStore ppProperties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            int GetState(out uint pdwState);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr pNotify);
            int UnregisterControlChangeNotify(IntPtr pNotify);
            int GetChannelCount(out uint pnChannelCount);
            int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
            int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
            int GetMasterVolumeLevel(out float pfLevelDB);
            int GetMasterVolumeLevelScalar(out float pfLevel);
            int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
            int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
            int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation
        {
            int GetPeakValue(out float pfPeak);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            int GetAudioSessionControl(IntPtr audioSessionGuid, uint streamFlags, out IntPtr sessionControl);
            int GetSimpleAudioVolume(IntPtr audioSessionGuid, uint streamFlags, out IntPtr audioVolume);
            int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            int GetCount(out int sessionCount);
            int GetSession(int sessionCount, out IAudioSessionControl session);
        }

        [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl
        {
            int GetState(out int pRetVal);
            int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        }

        [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            int GetState(out int pRetVal);
            int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
            int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
            int GetGroupingParam(out Guid pRetVal);
            int SetGroupingParam(ref Guid overrideValue, ref Guid eventContext);
            int RegisterAudioSessionNotification(IntPtr newNotifications);
            int UnregisterAudioSessionNotification(IntPtr newNotifications);
            int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int GetProcessId(out uint pRetVal);
            int IsSystemSoundsSession();
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            int SetMasterVolume(float fLevel, ref Guid eventContext);
            int GetMasterVolume(out float pfLevel);
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid eventContext);
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPolicyConfig
        {
            int GetMixFormat(string pszDeviceName, IntPtr ppFormat);
            int GetDeviceFormat(string pszDeviceName, int bDefault, IntPtr ppFormat);
            int ResetDeviceFormat(string pszDeviceName);
            int SetDeviceFormat(string pszDeviceName, IntPtr pEndpointFormat, IntPtr mixFormat);
            int GetProcessingPeriod(string pszDeviceName, int bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
            int SetProcessingPeriod(string pszDeviceName, IntPtr pmftPeriod);
            int GetShareMode(string pszDeviceName, IntPtr pMode);
            int SetShareMode(string pszDeviceName, IntPtr mode);
            int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bFxStore, ref PROPERTYKEY key, out PROPVARIANT pv);
            int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bFxStore, ref PROPERTYKEY key, ref PROPVARIANT pv);
            int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, ERole role);
            int SetEndpointVisibility(string pszDeviceName, int bVisible);
        }

        // Official THX Spatial Audio live COM service interfaces (C:\Windows\System32\VSSrv.exe)
        [ComImport, Guid("3b3af690-70a6-4dda-bbea-0b96493e9da3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IVSSrvTHXSettings
        {
            int Init(uint procId);
            int GetSpatialProcessingState(out int enabled);
            int SetSpatialProcessingState(int enabled);
            int GetProcessingMode(out uint procMode);
            int SetProcessingMode(uint procMode);
            int GetCustomRoomType(out uint roomType);
            int SetCustomRoomType(uint roomType);
            int GetCurrentModeEQGains([Out, MarshalAs(UnmanagedType.LPArray, SizeConst = 31)] float[] gain);
            int SetCurrentModeEQGains([In, MarshalAs(UnmanagedType.LPArray, SizeConst = 31)] float[] gain);
            int ResetCurrentModeEQGains();
            int GetListeningMode(out int isHeadphones);
            int SetListeningMode(int isHeadphones);
            int GetBassBoostState(out int enabled);
            int SetBassBoostState(int enabled);
            int GetDialogEnhanceState(out int enabled);
            int SetDialogEnhanceState(int enabled);
            int GetDRCLevel(out float val);
            int SetDRCLevel(float val);
            int GetParam(uint param, out float paramData);
            int SetParam(uint param, float paramData);
        }

        [ComImport, Guid("392375ff-8204-4a26-b4c5-af4b71aca729"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IVSSrvSettings
        {
            int Init(uint procId);
            int GetProcessingState(out int enabled);
            int SetProcessingState(int enabled);
        }

        public static readonly double[] Eq10BandHz = new double[] { 31, 63, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
        public static readonly string[] Eq10BandLabels = new string[] { "31Hz", "63Hz", "125Hz", "250Hz", "500Hz", "1kHz", "2kHz", "4kHz", "8kHz", "16kHz" };
        public static readonly double[] Thx31BandHz = new double[]
        {
            20, 25, 31.5, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500,
            630, 800, 1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500, 16000, 20000
        };

        // Well-known Windows Spatial Audio encoder fallbacks (also discovered dynamically from endpoint registry)
        private static readonly Guid GUID_WINDOWS_SONIC = new Guid("b53d940c-b846-4831-9f76-d102b9b725a0");
        private static readonly Guid GUID_DOLBY_ATMOS_HP = new Guid("1459ac38-3875-49bf-bb59-0fe80f4d395d");
        private static readonly Guid GUID_DOLBY_ATMOS_SPK = new Guid("4c81e564-c8ef-4ad9-9f2c-9ef995533790");
        private static readonly Guid GUID_DTS_HEADPHONE_X = new Guid("4444acb0-8dc0-4c2c-a0d8-2c76db470f86");
        private static readonly Guid GUID_DTS_VIRTUAL_X_SPK = new Guid("adafd3c6-ac4c-404a-836a-9615e9060564");

        // Core Audio / THX / Windows Spatial Audio PropertyKeys & VSSrv CLSIDs
        private static readonly Guid CLSID_VSSRV_THX_SETTINGS = new Guid("2ccfc059-a1c5-4408-bce5-0b23690da7a2");
        private static readonly Guid CLSID_VSSRV_SETTINGS = new Guid("087e4db6-0519-4a63-9099-9201915e1371");
        private static readonly Guid FMTID_THX_APO = new Guid("d5e8f0ab-4de6-4d91-ab21-68868dda6a4a");
        private static readonly Guid FMTID_SPATIAL_ACTIVE = new Guid("908dba32-edff-4c28-8e45-c918561f6748");
        private static readonly Guid FMTID_SPATIAL_CAPS = new Guid("a45429a4-aa63-4480-b7f8-3f2552daee93");
        private static readonly Guid FMTID_ENDPOINT_SYSFX = new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e");
        private static readonly Guid FMTID_LINKED_ENDPOINT = new Guid("24dbb0fc-9311-4b3d-9cf0-18ff155639d4");

        // Realtek Hardware APO (RtkMicUUn64.dll / RtkAPOMFX) live FxProperties GUID (PID 1=EnvEn, 2=EnvEax48B, 5=EqEn, 6=Eq10CentiDb40B, 7=EqFreq40B, 8=EqBw40B, 9=LoudnessEn)
        private static readonly Guid FMTID_REALTEK_APO_FX = new Guid("4b361010-def7-43a1-a5dc-071d955b62f7");
        private static readonly int[] RealtekEqDefaultFreqsHz = new int[] { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
        // Tighter high-Q biquad bandwidths eliminate 125-280 Hz upper-bass bleed for fast, punchy transients
        private static readonly int[] RealtekEqDefaultBwHz = new int[] { 22, 38, 72, 145, 340, 720, 1450, 2900, 5800, 11500 };
        private static readonly int[] Eq10ToThx31Indices = new int[] { 2, 5, 8, 11, 14, 17, 20, 23, 26, 29 };

        // Microsoft Audio Home Theater Effects (WMALFXGFXDSP.dll) + shared Windows SysFx live FxProperties GUIDs (all PID=2)
        private static readonly Guid FMTID_MS_BASS_BOOST_ENABLE = new Guid("5c3fd32e-0d40-4e2d-99fb-c91e96420be7"); // VT_BOOL
        private static readonly Guid FMTID_MS_BASS_BOOST_FREQ = new Guid("61e8acb9-f04f-4f40-a65f-8f49fab3ba10");   // VT_I4 (50..600 Hz)
        private static readonly Guid FMTID_MS_BASS_BOOST_LEVEL = new Guid("1864a4e0-efc1-45e6-a675-5786cbf3b9f0");  // VT_I4 (0..24 dB)
        private static readonly Guid FMTID_MS_LOUDNESS_ENABLE = new Guid("fc52a749-4be9-4510-896e-966ba6525980");   // VT_BOOL
        private static readonly Guid FMTID_MS_LOUDNESS_RELEASE = new Guid("9c00eeed-edce-4cd8-ae08-cb05e8ef57a0");  // VT_I4 (2..7)
        private static readonly Guid FMTID_MS_VIRTUAL_SURROUND = new Guid("b1103003-c191-4275-9fa0-8c282c724bce");  // VT_BOOL
        private static readonly Guid FMTID_MS_HP_VIRTUALIZATION = new Guid("d61b266c-5aee-456b-8424-7225477dae77"); // VT_BOOL

        private readonly object _vsSrvLock = new object();
        private IVSSrvTHXSettings _vsThxCom;
        private IVSSrvSettings _vsSrvCom;
        private bool _vsSrvConnected;
        private string _vsSrvLastError = "";

        private readonly Action<string, string, bool> _logger;
        private readonly Dictionary<SurroundEngineMode, Guid> _discoveredSpatialEncoders = new Dictionary<SurroundEngineMode, Guid>();
        private List<Tuple<string, bool>> _cachedThxTargets = new List<Tuple<string, bool>>();
        private bool _sequenceInitialized;

        private string _activeDeviceName = "Windows Default Audio Device";
        private string _activeDeviceId = "";
        private string _linkedSpeakerDeviceId = "";
        private string _linkedSpeakerDeviceName = "";
        private string _primaryThxEndpointId = "";
        private string _primaryPhysicalSpeakerId = "";
        private float _lastMasterVol = 0.5f;
        private bool _sysFxEnabled = true;
        private bool _dolbyDetected;
        private bool _dolbySpeakersDetected;
        private bool _dolbyHeadphonesDetected;
        private bool _thxDetected;
        private bool _dtsDetected;
        private EndpointApoKind _activeApoKind = EndpointApoKind.GenericWindows;
        private bool _anyRealtekApoDetected;
        private bool _anyMsHomeTheaterDetected;
        private string _thxApoProfileName = "";
        private AudioCapabilitiesInfo _capabilities;
        private SurroundEngineMode _surroundMode = SurroundEngineMode.StereoOff;
        private DolbyAudioPreset _dolbyPreset = DolbyAudioPreset.Dynamic;
        private bool _surroundVirtualizer = true;
        private bool _dialogueEnhancer;
        private bool _volumeLeveler;
        private SpatialRoomSize _roomSize = SpatialRoomSize.Studio;
        private DynamicRangeMode _dynamicRange = DynamicRangeMode.Off;
        private int _spatialWidthPct = 70;
        private bool _headphoneOpt;
        private bool _effectsBypass;
        private ThxSpatialMode _thxMode = ThxSpatialMode.Environmental;
        private ThxSpatialMode _lastNonOffThxMode = ThxSpatialMode.Environmental;
        private int _thxBassBoostPct = 20;
        private int _thxVoiceClarityPct = 30;
        private bool _thxSoundNorm;
        private ThxStageWidth _thxStageWidth = ThxStageWidth.Normal;
        private bool _overdriveEnabled;
        private SmartAmpOverdriveMode _overdriveMode = SmartAmpOverdriveMode.Off;
        private int _overdriveGainPct = 70;
        private int _overdriveBassPunchPct = 65;
        private int _overdriveSubwooferPct = 70;
        private bool _overdriveAntiDistort = true;
        private double _hiResBassDb;
        private double _hiResMidDb;
        private double _hiResTrebleDb;
        private double _spectralTiltDb;
        private double _reverbDecayFactor = 1.1;
        private bool _eqEnabled = true;
        private ThxEqPreset _eqPreset = ThxEqPreset.Default;
        private double[] _eqBands10 = new double[10];
        private string _smartAmpDrcFeature = "";
        private uint _thxApoSequenceNumber = 1;
        private string _lastHardwareApoSyncStatus = "Ready — Hardware APO synchronized";
        private string _activeMasterPresetKey = "";
        private double _balance;
        private bool _lastThxEventSignaled;

        public AudioCapabilitiesInfo Capabilities { get { return _capabilities ?? BuildCapabilitiesInfo(); } }
        public bool SysFxEnhancementsEnabled { get { return _sysFxEnabled; } }
        public SurroundEngineMode CurrentSurroundMode { get { return _surroundMode; } }
        public DolbyAudioPreset CurrentDolbyPreset { get { return _dolbyPreset; } }
        public bool SurroundVirtualizer { get { return _surroundVirtualizer; } }
        public bool DialogueEnhancer { get { return _dialogueEnhancer; } }
        public bool VolumeLeveler { get { return _volumeLeveler; } }
        public SpatialRoomSize CurrentRoomSize { get { return _roomSize; } }
        public DynamicRangeMode CurrentDynamicRange { get { return _dynamicRange; } }
        public int SpatialWidthPct { get { return _spatialWidthPct; } }
        public bool HeadphoneOptimization { get { return _headphoneOpt; } }
        public bool EffectsBypass { get { return _effectsBypass; } }
        public ThxSpatialMode CurrentThxMode { get { return _thxMode; } }
        public int ThxBassBoostPct { get { return _thxBassBoostPct; } }
        public int ThxVoiceClarityPct { get { return _thxVoiceClarityPct; } }
        public bool ThxSoundNormalization { get { return _thxSoundNorm; } }
        public ThxStageWidth ThxStageWidth { get { return _thxStageWidth; } }
        public bool OverdriveEnabled { get { return _overdriveEnabled; } }
        public SmartAmpOverdriveMode CurrentOverdriveMode { get { return _overdriveMode; } }
        public int OverdriveGainPct { get { return _overdriveGainPct; } }
        public int OverdriveBassPunchPct { get { return _overdriveBassPunchPct; } }
        public int OverdriveSubwooferPct { get { return _overdriveSubwooferPct; } }
        public bool OverdriveAntiDistort { get { return _overdriveAntiDistort; } }
        public double HiResBassDb { get { return _hiResBassDb; } }
        public double HiResMidDb { get { return _hiResMidDb; } }
        public double HiResTrebleDb { get { return _hiResTrebleDb; } }
        public double SpectralTiltDb { get { return _spectralTiltDb; } }
        public double ReverbDecayFactor { get { return _reverbDecayFactor; } }
        public bool EqEnabled { get { return _eqEnabled; } }
        public ThxEqPreset CurrentEqPreset { get { return _eqPreset; } }
        public string SmartAmpDrcFeature { get { return _smartAmpDrcFeature; } }
        public string LastHardwareApoSyncStatus { get { return _lastHardwareApoSyncStatus; } }
        public string ActiveMasterPresetKey { get { return _activeMasterPresetKey; } }
        public double Balance { get { return _balance; } }
        public bool DolbyDetected { get { return _dolbyDetected; } }
        public bool ThxDetected { get { return _thxDetected; } }
        public bool DtsDetected { get { return _dtsDetected; } }
        public string ThxApoProfileName { get { return _thxApoProfileName; } }
        public string LinkedSpeakerName { get { return _linkedSpeakerDeviceName; } }
        public string ActiveDeviceId { get { return _activeDeviceId; } }
        public string ActiveDeviceName { get { return _activeDeviceName; } }
        public bool LastThxEventSignaled { get { return _lastThxEventSignaled; } }
        public bool IsVsSrvComConnected { get { return _vsSrvConnected; } }
        public EndpointApoKind ActiveApoKind { get { return _activeApoKind; } }
        public bool HasRealtekApo { get { return _activeApoKind == EndpointApoKind.RealtekApo; } }
        public bool HasMicrosoftHomeTheaterApo { get { return _activeApoKind == EndpointApoKind.MicrosoftHomeTheater; } }
        public bool AnyRealtekApoDetected { get { return _anyRealtekApoDetected; } }
        public bool AnyMicrosoftHomeTheaterDetected { get { return _anyMsHomeTheaterDetected; } }
        public bool HasHardwareEqApo { get { return _activeApoKind == EndpointApoKind.RealtekApo || _activeApoKind == EndpointApoKind.ThxSpatial || _thxDetected; } }
        public bool IsActiveEndpointThx { get { return _activeApoKind == EndpointApoKind.ThxSpatial || IsEndpointThxVirtual(_activeDeviceId); } }
        public bool SupportsHardwareDrc { get { return _activeApoKind != EndpointApoKind.GenericWindows || _thxDetected; } }
        public bool SupportsSpatialRoomGeometry { get { return (_thxDetected && _surroundMode == SurroundEngineMode.ThxSpatial) || _activeApoKind == EndpointApoKind.RealtekApo; } }

        public List<SurroundEngineMode> GetDetectedSurroundEngines()
        {
            List<SurroundEngineMode> list = new List<SurroundEngineMode>();
            list.Add(SurroundEngineMode.StereoOff);
            if (_thxDetected) list.Add(SurroundEngineMode.ThxSpatial);
            if (_dolbySpeakersDetected) list.Add(SurroundEngineMode.DolbyAtmosSpeakers);
            if (_dolbyHeadphonesDetected) list.Add(SurroundEngineMode.DolbyAtmosHeadphones);
            if (_dtsDetected) list.Add(SurroundEngineMode.DtsSpatial);
            list.Add(SurroundEngineMode.WindowsSonic);
            return list;
        }

        public string GetActivePipelineDescription()
        {
            if (_effectsBypass) return "RAW BYPASS — All DSP & Spatial FX Disabled";
            if (_surroundMode == SurroundEngineMode.ThxSpatial)
                return string.Format("THX Spatial Audio ({0} · {1} · {2}) -> {3}",
                    _thxMode, _roomSize, _headphoneOpt ? "Headphones" : "Speakers",
                    string.IsNullOrEmpty(_linkedSpeakerDeviceName) ? _activeDeviceName : _linkedSpeakerDeviceName);
            if (_surroundMode == SurroundEngineMode.StereoOff)
                return "Stereo Direct (2.0) -> " + _activeDeviceName;
            return string.Format("{0} (Windows Spatial Encoder) -> {1}", FormatSurroundLabel(_surroundMode), _activeDeviceName);
        }

        public AudioController(Action<string, string, bool> logger)
        {
            _logger = logger;
            ReadTelemetry();
            SyncOutputTargetFromActiveDevice();
            DetectAudioCapabilities();
            if (_thxDetected)
            {
                ReadExistingThxApoSequence();
                TryConnectVsSrvCom();
            }
            if (_capabilities != null) _surroundMode = _capabilities.RecommendedEngine;
            DetectCurrentEndpointSpatialState();
        }

        private bool TryConnectVsSrvCom()
        {
            lock (_vsSrvLock)
            {
                if (_vsSrvConnected && _vsThxCom != null) return true;
                ReleaseVsSrvComLocked();
                try
                {
                    uint pid = (uint)Process.GetCurrentProcess().Id;
                    Type tThx = Type.GetTypeFromCLSID(CLSID_VSSRV_THX_SETTINGS);
                    if (tThx != null)
                    {
                        _vsThxCom = (IVSSrvTHXSettings)Activator.CreateInstance(tThx);
                        if (_vsThxCom != null) _vsThxCom.Init(pid);
                    }
                    Type tSrv = Type.GetTypeFromCLSID(CLSID_VSSRV_SETTINGS);
                    if (tSrv != null)
                    {
                        _vsSrvCom = (IVSSrvSettings)Activator.CreateInstance(tSrv);
                        if (_vsSrvCom != null) _vsSrvCom.Init(pid);
                    }
                    _vsSrvConnected = (_vsThxCom != null);
                    _vsSrvLastError = "";
                    if (_vsSrvConnected)
                        Log("Connected live to THX VSSrv.exe COM service (IVSSrvTHXSettings + IVSSrvSettings).", false);
                    return _vsSrvConnected;
                }
                catch (Exception ex)
                {
                    _vsSrvLastError = ex.Message;
                    ReleaseVsSrvComLocked();
                    return false;
                }
            }
        }

        private void ReleaseVsSrvComLocked()
        {
            _vsSrvConnected = false;
            if (_vsThxCom != null) { try { Marshal.ReleaseComObject(_vsThxCom); } catch { } _vsThxCom = null; }
            if (_vsSrvCom != null) { try { Marshal.ReleaseComObject(_vsSrvCom); } catch { } _vsSrvCom = null; }
        }

        private bool PushLiveToVsSrvCom()
        {
            lock (_vsSrvLock)
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    if (!_vsSrvConnected && !TryConnectVsSrvCom()) return false;
                    try
                    {
                        bool masterActive = !_effectsBypass;
                        bool spatialOn = !_effectsBypass && _surroundMode == SurroundEngineMode.ThxSpatial && _thxMode != ThxSpatialMode.Off;

                        if (_vsSrvCom != null)
                        {
                            _vsSrvCom.SetProcessingState(masterActive ? 1 : 0);
                        }

                        _vsThxCom.SetSpatialProcessingState(spatialOn ? 1 : 0);
                        _vsThxCom.SetListeningMode(_headphoneOpt ? 1 : 0);

                        uint procMode = 4u;
                        switch (_thxMode)
                        {
                            case ThxSpatialMode.Music: procMode = 0u; break;
                            case ThxSpatialMode.Movie: procMode = 1u; break;
                            case ThxSpatialMode.Competitive: procMode = 2u; break;
                            case ThxSpatialMode.Voice: procMode = 3u; break;
                            default: procMode = 4u; break;
                        }
                        _vsThxCom.SetProcessingMode(procMode);
                        _vsThxCom.SetCustomRoomType((uint)_roomSize);

                        // CRITICAL FOR PURE CLARITY: Never double-stack THX's muddy internal bass boost or dialog
                        // compressor on top of our surgical 31-band EQ curve! Keep internal DRC gentle (<= 30%) so
                        // our clean broadband EQ preamp delivers loud, open, uncompressed clarity with zero mud.
                        float drcLevel = (!_effectsBypass && _overdriveEnabled)
                            ? (float)Math.Round(ComputeHardwareDrcLevel() * 0.30)
                            : 0.0f;
                        _vsThxCom.SetBassBoostState(0);
                        _vsThxCom.SetDialogEnhanceState((!_effectsBypass && _thxMode == ThxSpatialMode.Voice) ? 1 : 0);
                        _vsThxCom.SetDRCLevel(drcLevel);

                        float[] eq31 = ComputeProtectedEq31Float(_headphoneOpt);
                        _vsThxCom.SetCurrentModeEQGains(eq31);
                        return true;
                    }
                    catch (Exception ex)
                    {
                        _vsSrvLastError = ex.Message;
                        ReleaseVsSrvComLocked();
                    }
                }
                return false;
            }
        }

        private void Log(string msg, bool warn)
        {
            if (_logger != null) _logger("AUDIO", msg, warn);
        }

        public double[] GetEqBands10Copy()
        {
            double[] copy = new double[10];
            Array.Copy(_eqBands10, copy, Math.Min(10, _eqBands10.Length));
            return copy;
        }

        private void SyncOutputTargetFromActiveDevice()
        {
            string n = _activeDeviceName ?? "";
            if (n.IndexOf("Headphone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Headset", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Earbud", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("AirPods", StringComparison.OrdinalIgnoreCase) >= 0)
                _headphoneOpt = true;
            else if (n.IndexOf("Speaker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("THX", StringComparison.OrdinalIgnoreCase) >= 0)
                _headphoneOpt = false;

            ResolveLinkedSpeakerEndpoint();
        }

        private void ResolveLinkedSpeakerEndpoint()
        {
            _linkedSpeakerDeviceId = "";
            _linkedSpeakerDeviceName = "";
            if (string.IsNullOrEmpty(_activeDeviceId)) return;
            try
            {
                string guid = StripEndpointPrefix(_activeDeviceId);
                using (RegistryKey pk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guid + @"\Properties"))
                {
                    if (pk != null)
                    {
                        string linked = pk.GetValue("{" + FMTID_LINKED_ENDPOINT.ToString() + "},0") as string;
                        if (!string.IsNullOrWhiteSpace(linked))
                        {
                            _linkedSpeakerDeviceId = linked.Trim();
                            _linkedSpeakerDeviceName = LookupFriendlyNameFromRegistry(_linkedSpeakerDeviceId);
                        }
                    }
                }
            }
            catch { }
        }

        public void LoadFromSettings(AppSettings s)
        {
            if (s == null) return;
            _surroundMode = s.AudioSurroundMode;
            _dolbyPreset = s.AudioDolbyPreset;
            _surroundVirtualizer = s.AudioSurroundVirtualizer;
            _dialogueEnhancer = s.AudioDialogueEnhancer;
            _volumeLeveler = s.AudioVolumeLeveler;
            _roomSize = s.AudioRoomSize;
            _dynamicRange = s.AudioDynamicRange;
            _spatialWidthPct = s.AudioSpatialWidthPct;
            _headphoneOpt = s.AudioHeadphoneOpt;
            _thxMode = s.AudioThxMode;
            _thxBassBoostPct = s.AudioThxBassBoostPct;
            _thxVoiceClarityPct = s.AudioThxVoiceClarityPct;
            _thxSoundNorm = s.AudioThxSoundNormalization;
            _thxStageWidth = s.AudioThxStageWidth;
            _overdriveEnabled = s.AudioOverdriveEnabled;
            _overdriveMode = s.AudioOverdriveMode;
            _overdriveGainPct = s.AudioOverdriveGainPct;
            _overdriveBassPunchPct = s.AudioOverdriveBassPunchPct;
            _overdriveSubwooferPct = s.AudioOverdriveSubwooferPct;
            _overdriveAntiDistort = s.AudioOverdriveAntiDistort;
            _hiResBassDb = ClampHiResDb(s.AudioHiResBassDb);
            _hiResMidDb = ClampHiResDb(s.AudioHiResMidDb);
            _hiResTrebleDb = ClampHiResDb(s.AudioHiResTrebleDb);
            _eqEnabled = s.AudioEqEnabled.HasValue ? s.AudioEqEnabled.Value : true;
            _eqPreset = s.AudioEqPreset;
            if (s.AudioEqBands10 != null && s.AudioEqBands10.Length == 10)
            {
                for (int i = 0; i < 10; i++) _eqBands10[i] = ClampEqDb(s.AudioEqBands10[i]);
            }
        }

        public bool IsEngineSupported(SurroundEngineMode mode)
        {
            if (mode == SurroundEngineMode.StereoOff || mode == SurroundEngineMode.WindowsSonic) return true;
            if (mode == SurroundEngineMode.ThxSpatial) return _thxDetected;
            if (mode == SurroundEngineMode.DolbyAtmosSpeakers) return _dolbySpeakersDetected || _dolbyDetected;
            if (mode == SurroundEngineMode.DolbyAtmosHeadphones) return _dolbyHeadphonesDetected || _dolbyDetected;
            if (mode == SurroundEngineMode.DtsSpatial) return _dtsDetected;
            return false;
        }

        private void DetectAudioCapabilities()
        {
            _discoveredSpatialEncoders.Clear();
            _discoveredSpatialEncoders[SurroundEngineMode.WindowsSonic] = GUID_WINDOWS_SONIC;

            _dolbyDetected = Directory.Exists(@"C:\Program Files\Dolby")
                || Directory.Exists(@"C:\Windows\System32\dolbyaposvc")
                || RegistryKeyExists(Registry.LocalMachine, @"SOFTWARE\Dolby");
            _dtsDetected = Directory.Exists(@"C:\Program Files\DTS")
                || RegistryKeyExists(Registry.LocalMachine, @"SOFTWARE\DTS");
            _dolbySpeakersDetected = _dolbyDetected;
            _dolbyHeadphonesDetected = _dolbyDetected;

            // STRICT TRUE-APO DETECTION: only report THX Spatial when an active audio endpoint genuinely loads THXOutAPO!
            _cachedThxTargets = ScanActiveThxEndpointTargets();
            _thxDetected = (_cachedThxTargets.Count > 0) || _vsSrvConnected;
            _primaryThxEndpointId = _cachedThxTargets.Count > 0 ? _cachedThxTargets[0].Item1 : "";

            // Classify the real loaded APO on the active endpoint and across all active playback devices
            _activeApoKind = DetectEndpointApoKind(_activeDeviceId);
            _anyRealtekApoDetected = (_activeApoKind == EndpointApoKind.RealtekApo);
            _anyMsHomeTheaterDetected = (_activeApoKind == EndpointApoKind.MicrosoftHomeTheater);

            // Identify linked physical speaker endpoint (e.g. Speakers (Realtek USB Audio))
            ResolvePhysicalAndThxEndpoints();

            ScanEndpointSpatialEncoders(_activeDeviceId);
            if (!string.IsNullOrEmpty(_linkedSpeakerDeviceId)) ScanEndpointSpatialEncoders(_linkedSpeakerDeviceId);
            if (!string.IsNullOrEmpty(_primaryPhysicalSpeakerId)) ScanEndpointSpatialEncoders(_primaryPhysicalSpeakerId);
            foreach (AudioOutputDeviceInfo dev in GetActiveOutputDevices())
            {
                ScanEndpointSpatialEncoders(dev.Id);
                EndpointApoKind k = DetectEndpointApoKind(dev.Id);
                if (k == EndpointApoKind.RealtekApo) _anyRealtekApoDetected = true;
                else if (k == EndpointApoKind.MicrosoftHomeTheater) _anyMsHomeTheaterDetected = true;
            }

            if (_thxDetected)
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\THX\THXSpatialAudio"))
                    {
                        if (k != null)
                        {
                            object drc = k.GetValue("DRCFeature");
                            if (drc != null) _smartAmpDrcFeature = drc.ToString().Trim();
                        }
                    }
                }
                catch { }
            }
            if (string.IsNullOrEmpty(_smartAmpDrcFeature))
            {
                if (_activeApoKind == EndpointApoKind.RealtekApo) _smartAmpDrcFeature = "Realtek APO Loudness";
                else if (_activeApoKind == EndpointApoKind.MicrosoftHomeTheater) _smartAmpDrcFeature = "Windows Loudness EQ";
            }
            _capabilities = BuildCapabilitiesInfo();
        }

        private void ResolvePhysicalAndThxEndpoints()
        {
            // If THX endpoint exists, read its linked physical speaker target
            if (!string.IsNullOrEmpty(_primaryThxEndpointId))
            {
                try
                {
                    string guid = StripEndpointPrefix(_primaryThxEndpointId);
                    using (RegistryKey pk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guid + @"\Properties"))
                    {
                        if (pk != null)
                        {
                            string linked = pk.GetValue("{" + FMTID_LINKED_ENDPOINT.ToString() + "},0") as string;
                            if (!string.IsNullOrWhiteSpace(linked))
                            {
                                string cand = linked.Trim();
                                string candName = LookupFriendlyNameFromRegistry(cand);
                                if (candName.IndexOf("THX", StringComparison.OrdinalIgnoreCase) < 0 &&
                                    candName.IndexOf("Chat", StringComparison.OrdinalIgnoreCase) < 0 &&
                                    DetectEndpointApoKind(cand) != EndpointApoKind.ThxSpatial)
                                {
                                    _primaryPhysicalSpeakerId = cand;
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            if (string.IsNullOrEmpty(_primaryPhysicalSpeakerId))
            {
                string fallbackRealtek = null;
                foreach (AudioOutputDeviceInfo d in GetActiveOutputDevices())
                {
                    if (d.Name.IndexOf("THX", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        d.Name.IndexOf("Chat", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (d.Name.IndexOf("Speaker", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _primaryPhysicalSpeakerId = d.Id;
                        break;
                    }
                    if (fallbackRealtek == null &&
                        (d.Name.IndexOf("Headphone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         d.Name.IndexOf("Realtek", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        fallbackRealtek = d.Id;
                    }
                }
                if (string.IsNullOrEmpty(_primaryPhysicalSpeakerId) && !string.IsNullOrEmpty(fallbackRealtek))
                    _primaryPhysicalSpeakerId = fallbackRealtek;
            }
        }

        private bool IsEndpointThxVirtual(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return false;
            foreach (Tuple<string, bool> t in _cachedThxTargets)
                if (string.Equals(t.Item1, deviceId, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private void ScanEndpointSpatialEncoders(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId)) return;
            string guid = StripEndpointPrefix(deviceId);
            try
            {
                using (RegistryKey pk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guid + @"\Properties"))
                {
                    if (pk == null) return;
                    string prefix = "{" + FMTID_SPATIAL_CAPS.ToString() + "},";
                    for (int pid = 1; pid <= 16; pid++)
                    {
                        byte[] blob = pk.GetValue(prefix + pid) as byte[];
                        if (blob == null || blob.Length < 792) continue;

                        string encName = ExtractUtf16NullTerminated(blob, 8, Math.Min(160, blob.Length - 8));
                        byte[] gBytes = new byte[16];
                        Array.Copy(blob, 776, gBytes, 0, 16);
                        Guid encGuid = new Guid(gBytes);
                        if (encGuid == Guid.Empty) continue;

                        if (encName.IndexOf("Windows Sonic", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            _discoveredSpatialEncoders[SurroundEngineMode.WindowsSonic] = encGuid;
                        }
                        else if (encName.IndexOf("Dolby Atmos", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            _dolbyDetected = true;
                            if (encName.IndexOf("Headphone", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                _dolbyHeadphonesDetected = true;
                                _discoveredSpatialEncoders[SurroundEngineMode.DolbyAtmosHeadphones] = encGuid;
                            }
                            else
                            {
                                _dolbySpeakersDetected = true;
                                _discoveredSpatialEncoders[SurroundEngineMode.DolbyAtmosSpeakers] = encGuid;
                            }
                        }
                        else if (encName.IndexOf("DTS", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            _dtsDetected = true;
                            if (encName.IndexOf("Speaker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                !_discoveredSpatialEncoders.ContainsKey(SurroundEngineMode.DtsSpatial))
                            {
                                _discoveredSpatialEncoders[SurroundEngineMode.DtsSpatial] = encGuid;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void DetectCurrentEndpointSpatialState()
        {
            if (IsEndpointThxVirtual(_activeDeviceId))
            {
                _surroundMode = SurroundEngineMode.ThxSpatial;
                return;
            }
            string probeId = !string.IsNullOrEmpty(_activeDeviceId) ? _activeDeviceId : _primaryPhysicalSpeakerId;
            if (string.IsNullOrEmpty(probeId)) return;
            try
            {
                string guid = StripEndpointPrefix(probeId);
                using (RegistryKey pk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guid + @"\Properties"))
                {
                    if (pk == null) return;
                    byte[] sp = pk.GetValue("{" + FMTID_SPATIAL_ACTIVE.ToString() + "},2") as byte[];
                    if (sp != null && sp.Length >= 32)
                    {
                        uint enabled = BitConverter.ToUInt32(sp, 12);
                        if (enabled == 1)
                        {
                            byte[] gBytes = new byte[16];
                            Array.Copy(sp, 16, gBytes, 0, 16);
                            Guid activeGuid = new Guid(gBytes);
                            foreach (KeyValuePair<SurroundEngineMode, Guid> kv in _discoveredSpatialEncoders)
                            {
                                if (kv.Value == activeGuid) { _surroundMode = kv.Key; return; }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private AudioCapabilitiesInfo BuildCapabilitiesInfo()
        {
            int ch = 2, rate = 48000, bits = 24;
            string apo = "Windows Native Audio Pipeline";
            bool sysFx = true;
            ReadEndpointHardwareInfo(_activeDeviceId, out ch, out rate, out bits, out apo, out sysFx);
            _sysFxEnabled = sysFx;

            AudioCapabilitiesInfo info = new AudioCapabilitiesInfo();
            info.CodecName = _activeDeviceName;
            info.ActiveApoName = apo;
            info.Channels = ch;
            info.SampleRateHz = rate;
            info.BitsPerSample = bits;
            info.FormatSummary = string.Format("{0}ch · {1}-bit / {2:F1} kHz", ch, bits, rate / 1000.0);
            info.SysFxEnhancementsEnabled = sysFx;
            info.SupportsWindowsSonic = true;
            info.SupportsThxSpatial = _thxDetected;
            info.SupportsDolbyAtmos = _dolbyDetected;
            info.SupportsDtsSpatial = _dtsDetected;
            info.RecommendedEngine = _thxDetected ? SurroundEngineMode.ThxSpatial : SurroundEngineMode.StereoOff;

            List<string> engines = new List<string>();
            if (_thxDetected) engines.Add("THX Spatial APO");
            if (_activeApoKind == EndpointApoKind.RealtekApo) engines.Add("Realtek 10-Band EQ APO");
            else if (_activeApoKind == EndpointApoKind.MicrosoftHomeTheater) engines.Add("MS Home Theater Effects");
            if (_dolbyDetected) engines.Add("Dolby Atmos");
            if (_dtsDetected) engines.Add("DTS:X");
            engines.Add("Windows Sonic");
            string linkedNote = !string.IsNullOrEmpty(_linkedSpeakerDeviceName) ? (" -> " + _linkedSpeakerDeviceName) : "";
            info.SummaryLine = string.Format("{0}{1} | {2} | {3} | Engines: {4}",
                _activeDeviceName, linkedNote, apo, info.FormatSummary, string.Join(", ", engines.ToArray()));
            return info;
        }

        public bool SetNativeAudioEnhancements(bool enable)
        {
            bool ok = false;
            try
            {
                PROPERTYKEY pk = new PROPERTYKEY { fmtid = FMTID_ENDPOINT_SYSFX, pid = 5 };
                PROPVARIANT pv = new PROPVARIANT { vt = VT_UI4, ulVal = enable ? 0u : 1u };

                foreach (string epId in GetAllTargetSpeakerEndpointIds())
                {
                    if (TryPolicyConfigSetProperty(epId, true, ref pk, ref pv)) ok = true;
                }
                if (ok)
                {
                    _sysFxEnabled = enable;
                    if (_capabilities != null) _capabilities.SysFxEnhancementsEnabled = enable;
                    SignalThxApoUpdateEvent();
                    Log(enable
                        ? "Enabled Windows Audio Enhancements (SysFx = ON) on detected speakers."
                        : "Disabled Windows Audio Enhancements (SysFx = OFF -> Raw Bypass) on detected speakers.", false);
                }
                else
                {
                    Log("Toggling Windows SysFx Audio Enhancements requires Administrator rights.", true);
                }
            }
            catch
            {
                Log("Toggling Windows SysFx Audio Enhancements requires Administrator rights.", true);
            }
            return ok;
        }

        private List<string> GetAllTargetSpeakerEndpointIds()
        {
            List<string> ids = new List<string>();
            if (!string.IsNullOrWhiteSpace(_activeDeviceId)) ids.Add(_activeDeviceId);
            if (!string.IsNullOrWhiteSpace(_linkedSpeakerDeviceId) && !ContainsIgnoreCase(ids, _linkedSpeakerDeviceId))
                ids.Add(_linkedSpeakerDeviceId);
            if (!string.IsNullOrWhiteSpace(_primaryPhysicalSpeakerId) && !ContainsIgnoreCase(ids, _primaryPhysicalSpeakerId))
                ids.Add(_primaryPhysicalSpeakerId);
            foreach (Tuple<string, bool> ep in _cachedThxTargets)
            {
                if (!ContainsIgnoreCase(ids, ep.Item1)) ids.Add(ep.Item1);
            }
            return ids;
        }

        private static bool ContainsIgnoreCase(List<string> list, string val)
        {
            foreach (string s in list)
                if (string.Equals(s, val, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private string _lastLivePlayingEndpointId = "";

        private static float GetEndpointPeakValue(IMMDeviceEnumerator en, string deviceId)
        {
            if (en == null || string.IsNullOrEmpty(deviceId)) return 0.0f;
            IMMDevice dev = null;
            IAudioMeterInformation meter = null;
            try
            {
                if (en.GetDevice(deviceId, out dev) != 0 || dev == null) return 0.0f;
                Guid meterIid = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
                object mObj;
                if (dev.Activate(ref meterIid, CLSCTX_ALL, IntPtr.Zero, out mObj) == 0)
                {
                    meter = mObj as IAudioMeterInformation;
                    if (meter != null)
                    {
                        float pk;
                        if (meter.GetPeakValue(out pk) == 0) return pk;
                    }
                }
            }
            catch { }
            finally
            {
                if (meter != null) Marshal.ReleaseComObject(meter);
                if (dev != null) Marshal.ReleaseComObject(dev);
            }
            return 0.0f;
        }

        private string ResolveActiveAudioEndpointId(IMMDeviceEnumerator enumerator, string defaultDevId)
        {
            if (enumerator == null) return defaultDevId ?? "";
            float defPeak = GetEndpointPeakValue(enumerator, defaultDevId);
            if (defPeak > 0.0005f)
            {
                _lastLivePlayingEndpointId = defaultDevId ?? "";
                return defaultDevId ?? "";
            }

            // Default endpoint is currently silent: check if another active physical speaker/headphone endpoint has live audio playing right now!
            try
            {
                float bestPeak = 0.0005f;
                string bestId = null;
                string fallbackPhysicalId = null;
                foreach (AudioOutputDeviceInfo d in GetActiveOutputDevices())
                {
                    if (string.IsNullOrEmpty(d.Id)) continue;
                    float pk = GetEndpointPeakValue(enumerator, d.Id);
                    if (pk > bestPeak)
                    {
                        bestPeak = pk;
                        bestId = d.Id;
                    }
                    if (fallbackPhysicalId == null &&
                        d.Name.IndexOf("Chat", StringComparison.OrdinalIgnoreCase) < 0 &&
                        (d.Name.IndexOf("Speaker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         d.Name.IndexOf("Headphone", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        fallbackPhysicalId = d.Id;
                    }
                }
                if (!string.IsNullOrEmpty(bestId))
                {
                    _lastLivePlayingEndpointId = bestId;
                    return bestId;
                }
                if (!string.IsNullOrEmpty(_lastLivePlayingEndpointId))
                    return _lastLivePlayingEndpointId;
                string defName = LookupFriendlyNameFromRegistry(defaultDevId);
                if (defName.IndexOf("Chat (THX", StringComparison.OrdinalIgnoreCase) >= 0 && !string.IsNullOrEmpty(fallbackPhysicalId))
                    return fallbackPhysicalId;
            }
            catch { }

            return defaultDevId ?? "";
        }

        private void WithDefaultEndpoint(Action<IAudioEndpointVolume, IAudioMeterInformation, string> action)
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice defaultDev = null;
            IMMDevice device = null;
            IAudioEndpointVolume vol = null;
            IAudioMeterInformation meter = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
                enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(t);
                if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out defaultDev) != 0 || defaultDev == null)
                    return;

                string defId;
                defaultDev.GetId(out defId);
                string resolvedId = ResolveActiveAudioEndpointId(enumerator, defId);
                if (!string.IsNullOrEmpty(resolvedId) && !string.Equals(resolvedId, defId, StringComparison.OrdinalIgnoreCase))
                {
                    if (enumerator.GetDevice(resolvedId, out device) != 0 || device == null)
                        device = defaultDev;
                }
                else
                {
                    device = defaultDev;
                }

                string devId;
                device.GetId(out devId);
                Guid volIid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
                object volObj;
                if (device.Activate(ref volIid, CLSCTX_ALL, IntPtr.Zero, out volObj) == 0)
                    vol = volObj as IAudioEndpointVolume;

                Guid meterIid = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
                object meterObj;
                if (device.Activate(ref meterIid, CLSCTX_ALL, IntPtr.Zero, out meterObj) == 0)
                    meter = meterObj as IAudioMeterInformation;

                action(vol, meter, devId ?? "");
            }
            catch { }
            finally
            {
                if (meter != null) Marshal.ReleaseComObject(meter);
                if (vol != null) Marshal.ReleaseComObject(vol);
                if (device != null && !object.ReferenceEquals(device, defaultDev)) Marshal.ReleaseComObject(device);
                if (defaultDev != null) Marshal.ReleaseComObject(defaultDev);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
        }

        public List<AudioSessionItem> GetActiveAudioSessions()
        {
            List<AudioSessionItem> list = new List<AudioSessionItem>();
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioSessionManager2 mgr = null;
            IAudioSessionEnumerator senum = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
                enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(t);
                if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out device) != 0 || device == null)
                    return list;

                string defId;
                device.GetId(out defId);
                string resolvedId = ResolveActiveAudioEndpointId(enumerator, defId);
                if (!string.IsNullOrEmpty(resolvedId) && !string.Equals(resolvedId, defId, StringComparison.OrdinalIgnoreCase))
                {
                    IMMDevice altDev;
                    if (enumerator.GetDevice(resolvedId, out altDev) == 0 && altDev != null)
                    {
                        Marshal.ReleaseComObject(device);
                        device = altDev;
                    }
                }

                Guid mgrIid = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
                object mgrObj;
                if (device.Activate(ref mgrIid, CLSCTX_ALL, IntPtr.Zero, out mgrObj) != 0) return list;
                mgr = mgrObj as IAudioSessionManager2;
                if (mgr == null || mgr.GetSessionEnumerator(out senum) != 0 || senum == null) return list;

                int count;
                senum.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl ctl = null;
                    try
                    {
                        if (senum.GetSession(i, out ctl) != 0 || ctl == null) continue;
                        IAudioSessionControl2 ctl2 = ctl as IAudioSessionControl2;
                        ISimpleAudioVolume sv = ctl as ISimpleAudioVolume;
                        if (ctl2 == null || sv == null) continue;
                        if (ctl2.IsSystemSoundsSession() == 0) continue;

                        uint pid;
                        ctl2.GetProcessId(out pid);
                        if (pid == 0) continue;

                        string appName = "PID " + pid;
                        try
                        {
                            using (Process p = Process.GetProcessById((int)pid)) { appName = p.ProcessName; }
                        }
                        catch { }

                        float v;
                        bool muted;
                        sv.GetMasterVolume(out v);
                        sv.GetMute(out muted);

                        list.Add(new AudioSessionItem
                        {
                            ProcessId = (int)pid,
                            AppName = appName,
                            VolumePct = (int)Math.Round(v * 100.0f),
                            IsMuted = muted
                        });
                    }
                    finally { if (ctl != null) Marshal.ReleaseComObject(ctl); }
                }
            }
            catch { }
            finally
            {
                if (senum != null) Marshal.ReleaseComObject(senum);
                if (mgr != null) Marshal.ReleaseComObject(mgr);
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
            return list;
        }

        public bool SetAppSessionVolume(int processId, int volumePct, bool? muteOverride)
        {
            bool updated = false;
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioSessionManager2 mgr = null;
            IAudioSessionEnumerator senum = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
                enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(t);
                if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out device) != 0 || device == null)
                    return false;
                Guid mgrIid = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
                object mgrObj;
                if (device.Activate(ref mgrIid, CLSCTX_ALL, IntPtr.Zero, out mgrObj) != 0) return false;
                mgr = mgrObj as IAudioSessionManager2;
                if (mgr == null || mgr.GetSessionEnumerator(out senum) != 0 || senum == null) return false;

                int count;
                senum.GetCount(out count);
                Guid ctx = Guid.Empty;
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl ctl = null;
                    try
                    {
                        if (senum.GetSession(i, out ctl) != 0 || ctl == null) continue;
                        IAudioSessionControl2 ctl2 = ctl as IAudioSessionControl2;
                        ISimpleAudioVolume sv = ctl as ISimpleAudioVolume;
                        if (ctl2 == null || sv == null) continue;
                        uint pid;
                        ctl2.GetProcessId(out pid);
                        if ((int)pid == processId)
                        {
                            float scalar = Math.Max(0, Math.Min(100, volumePct)) / 100.0f;
                            sv.SetMasterVolume(scalar, ref ctx);
                            if (muteOverride.HasValue) sv.SetMute(muteOverride.Value, ref ctx);
                            updated = true;
                        }
                    }
                    finally { if (ctl != null) Marshal.ReleaseComObject(ctl); }
                }
            }
            catch { }
            finally
            {
                if (senum != null) Marshal.ReleaseComObject(senum);
                if (mgr != null) Marshal.ReleaseComObject(mgr);
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
            return updated;
        }

        public List<AudioOutputDeviceInfo> GetActiveOutputDevices()
        {
            List<AudioOutputDeviceInfo> list = new List<AudioOutputDeviceInfo>();
            try
            {
                using (RegistryKey render = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"))
                {
                    if (render == null) return list;
                    foreach (string sub in render.GetSubKeyNames())
                    {
                        using (RegistryKey dk = render.OpenSubKey(sub))
                        {
                            if (dk == null) continue;
                            object stateObj = dk.GetValue("DeviceState");
                            int state = stateObj != null ? Convert.ToInt32(stateObj) : 0;
                            if (state != 1) continue;

                            string fullId = "{0.0.0.00000000}." + sub;
                            string friendly = LookupFriendlyNameFromRegistry(fullId);
                            list.Add(new AudioOutputDeviceInfo
                            {
                                Id = fullId,
                                Name = string.IsNullOrWhiteSpace(friendly) ? sub : friendly,
                                IsDefault = string.Equals(fullId, _activeDeviceId, StringComparison.OrdinalIgnoreCase)
                            });
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        public bool SetDefaultOutputDevice(string deviceId)
        {
            return SetDefaultOutputDeviceInternal(deviceId, true);
        }

        private bool SetDefaultOutputDeviceInternal(string deviceId, bool applyApoAfter)
        {
            if (string.IsNullOrWhiteSpace(deviceId)) return false;
            _lastLivePlayingEndpointId = deviceId;
            IPolicyConfig pc = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"));
                if (t == null) return false;
                pc = (IPolicyConfig)Activator.CreateInstance(t);
                pc.SetDefaultEndpoint(deviceId, ERole.eConsole);
                pc.SetDefaultEndpoint(deviceId, ERole.eMultimedia);
                pc.SetDefaultEndpoint(deviceId, ERole.eCommunications);
                _activeDeviceId = deviceId;
                _activeDeviceName = LookupFriendlyNameFromRegistry(deviceId);
                _activeApoKind = DetectEndpointApoKind(deviceId);
                SyncOutputTargetFromActiveDevice();
                _capabilities = BuildCapabilitiesInfo();
                if (applyApoAfter) ApplyHardwareApoProfile();
                Log("Active default output -> " + _activeDeviceName, false);
                return true;
            }
            catch { return false; }
            finally { if (pc != null) Marshal.ReleaseComObject(pc); }
        }

        public AudioTelemetry ReadTelemetry()
        {
            AudioTelemetry a = new AudioTelemetry();
            WithDefaultEndpoint(delegate(IAudioEndpointVolume vol, IAudioMeterInformation meter, string devId)
            {
                a.Available = vol != null;
                if (!string.Equals(_activeDeviceId, devId, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(devId))
                {
                    _activeDeviceId = devId;
                    string name = LookupFriendlyNameFromRegistry(devId);
                    if (!string.IsNullOrWhiteSpace(name)) _activeDeviceName = name;
                    _activeApoKind = DetectEndpointApoKind(devId);
                    ResolveLinkedSpeakerEndpoint();
                    _capabilities = BuildCapabilitiesInfo();
                }
                a.ActiveDeviceId = _activeDeviceId;
                a.ActiveDeviceName = _activeDeviceName;
                if (vol != null)
                {
                    float scalar;
                    bool muted;
                    if (vol.GetMasterVolumeLevelScalar(out scalar) == 0)
                    {
                        _lastMasterVol = scalar;
                        a.MasterVolumePct = (int)Math.Round(scalar * 100.0f);
                    }
                    if (vol.GetMute(out muted) == 0) a.IsMuted = muted;
                }
                if (meter != null)
                {
                    float pk;
                    if (meter.GetPeakValue(out pk) == 0) a.PeakLevel = pk;
                }
            });

            a.SysFxEnhancementsEnabled = _sysFxEnabled;
            a.DolbyDetected = _dolbyDetected;
            a.ThxDetected = _thxDetected;
            a.DtsDetected = _dtsDetected;
            a.Capabilities = Capabilities;
            a.SurroundMode = _surroundMode;
            a.DolbyPreset = _dolbyPreset;
            a.SurroundVirtualizer = _surroundVirtualizer;
            a.DialogueEnhancer = _dialogueEnhancer;
            a.VolumeLeveler = _volumeLeveler;
            a.RoomSize = _roomSize;
            a.DynamicRange = _dynamicRange;
            a.SpatialWidthPct = _spatialWidthPct;
            a.HeadphoneOptimization = _headphoneOpt;
            a.EffectsBypass = _effectsBypass;
            a.ThxMode = _thxMode;
            a.ThxBassBoostPct = _thxBassBoostPct;
            a.ThxVoiceClarityPct = _thxVoiceClarityPct;
            a.ThxSoundNormalization = _thxSoundNorm;
            a.ThxStageWidth = _thxStageWidth;
            a.OverdriveEnabled = _overdriveEnabled;
            a.OverdriveMode = _overdriveMode;
            a.OverdriveGainPct = _overdriveGainPct;
            a.OverdriveBassPunchPct = _overdriveBassPunchPct;
            a.OverdriveSubwooferPct = _overdriveSubwooferPct;
            a.OverdriveAntiDistort = _overdriveAntiDistort;
            a.HiResBassDb = _hiResBassDb;
            a.HiResMidDb = _hiResMidDb;
            a.HiResTrebleDb = _hiResTrebleDb;
            a.EqEnabled = _eqEnabled;
            a.EqPreset = _eqPreset;
            a.EqBands10 = GetEqBands10Copy();
            a.SmartAmpDrcFeature = _smartAmpDrcFeature;
            a.HardwareApoSyncStatus = _lastHardwareApoSyncStatus;
            return a;
        }

        public void SetMasterVolume(int percent)
        {
            float prevVol = _lastMasterVol;
            float scalar = Math.Max(0, Math.Min(100, percent)) / 100.0f;
            _lastMasterVol = scalar;
            WithDefaultEndpoint(delegate(IAudioEndpointVolume vol, IAudioMeterInformation meter, string devId)
            {
                if (vol == null) return;
                Guid ctx = Guid.Empty;
                vol.SetMasterVolumeLevelScalar(scalar, ref ctx);
                if (Math.Abs(_balance) > 0.01) ApplyChannelBalanceInternal(vol, scalar, _balance);
            });
            // Dynamically tighten or relax anti-clipping headroom as master volume moves through loud zone (>= 55%)
            if (_overdriveAntiDistort && !_effectsBypass &&
                ((scalar >= 0.52f || prevVol >= 0.52f) && Math.Abs(scalar - prevVol) >= 0.03f))
            {
                ApplyHardwareApoProfile();
            }
        }

        public void SetMute(bool muted)
        {
            WithDefaultEndpoint(delegate(IAudioEndpointVolume vol, IAudioMeterInformation meter, string devId)
            {
                if (vol == null) return;
                Guid ctx = Guid.Empty;
                vol.SetMute(muted, ref ctx);
            });
        }

        public void SetBalance(double balance)
        {
            _balance = Math.Max(-1.0, Math.Min(1.0, balance));
            WithDefaultEndpoint(delegate(IAudioEndpointVolume vol, IAudioMeterInformation meter, string devId)
            {
                if (vol == null) return;
                float curScalar = _lastMasterVol;
                try { float live; if (vol.GetMasterVolumeLevelScalar(out live) == 0) curScalar = live; } catch { }
                _lastMasterVol = curScalar;
                ApplyChannelBalanceInternal(vol, curScalar, _balance);
            });
        }

        private static void ApplyChannelBalanceInternal(IAudioEndpointVolume vol, float masterScalar, double balance)
        {
            uint ch;
            if (vol.GetChannelCount(out ch) != 0 || ch < 2) return;
            float left = balance > 0 ? (float)(masterScalar * (1.0 - balance)) : masterScalar;
            float right = balance < 0 ? (float)(masterScalar * (1.0 + balance)) : masterScalar;
            Guid ctx = Guid.Empty;
            vol.SetChannelVolumeLevelScalar(0, left, ref ctx);
            vol.SetChannelVolumeLevelScalar(1, right, ref ctx);
        }

        public string GetActiveSpatialSummary()
        {
            return FormatSurroundLabel(_surroundMode) + (_effectsBypass ? " [BYPASS]" : "");
        }

        public string GetLiveAcousticTelemetryLine()
        {
            double[] eq31 = ComputeProtectedEq31(_headphoneOpt);
            double low = eq31[5];   // 63 Hz
            double mid = eq31[17];  // 1000 Hz
            double high = eq31[26]; // 8000 Hz
            double shift = _lastHeadroomShiftDb;
            string limTag = _overdriveAntiDistort
                ? (shift > 0.05 ? string.Format("AntiClip:-{0:F1}dB", shift) : "AntiClip:Clean")
                : "Limiter:OFF";
            return string.Format("Bass(63Hz):{0:+0.0;-0.0;0.0} | Mid(1kHz):{1:+0.0;-0.0;0.0} | Treble(8kHz):{2:+0.0;-0.0;0.0} dB | DRC:{3}% | {4}",
                low, mid, high, ComputeHardwareDrcLevel(), limTag);
        }

        public void ResetAllAudioFlat()
        {
            _effectsBypass = false;
            _hiResBassDb = 0.0;
            _hiResMidDb = 0.0;
            _hiResTrebleDb = 0.0;
            _spectralTiltDb = 0.0;
            _reverbDecayFactor = 1.1;
            _eqPreset = ThxEqPreset.Flat;
            _eqEnabled = true;
            Array.Clear(_eqBands10, 0, 10);
            _thxBassBoostPct = 0;
            _thxVoiceClarityPct = 0;
            _thxSoundNorm = false;
            _overdriveEnabled = false;
            _overdriveMode = SmartAmpOverdriveMode.Off;
            _overdriveGainPct = 0;
            _overdriveBassPunchPct = 0;
            _overdriveSubwooferPct = 0;
            _dynamicRange = DynamicRangeMode.Off;
            _spatialWidthPct = 65;
            _roomSize = SpatialRoomSize.Studio;
            _thxStageWidth = ThxStageWidth.Normal;
            ApplyHardwareApoProfile();
            Log("Reset all EQ, Tone, Bass/Mid/Treble, and Smart Amp dials to Flat reference.", false);
        }

        public void SetSurroundMode(SurroundEngineMode mode)
        {
            _surroundMode = mode;
            if (mode == SurroundEngineMode.DolbyAtmosHeadphones) _headphoneOpt = true;
            else if (mode == SurroundEngineMode.DolbyAtmosSpeakers) _headphoneOpt = false;
            if (mode == SurroundEngineMode.ThxSpatial && _thxMode == ThxSpatialMode.Off)
                _thxMode = ThxSpatialMode.Music;

            // Never silently hijack the user's playback device mid-stream; only recover if stuck on silent Chat THX endpoint
            if (_activeDeviceName != null &&
                _activeDeviceName.IndexOf("Chat (THX", StringComparison.OrdinalIgnoreCase) >= 0 &&
                !string.IsNullOrEmpty(_primaryPhysicalSpeakerId))
            {
                SetDefaultOutputDeviceInternal(_primaryPhysicalSpeakerId, false);
            }

            ApplyHardwareApoProfile();
            Log("Audio Surround Engine -> " + FormatSurroundLabel(mode) + " | " + _lastHardwareApoSyncStatus, false);
        }

        public void ApplyDolbyPreset(DolbyAudioPreset preset)
        {
            _dolbyPreset = preset;
            ApplyHardwareApoProfile();
        }

        public void SetDolbyEnhancements(bool virtualizer, bool dialogue, bool leveler)
        {
            _surroundVirtualizer = virtualizer;
            _dialogueEnhancer = dialogue;
            _volumeLeveler = leveler;
            ApplyHardwareApoProfile();
        }

        public void ApplyThxMode(ThxSpatialMode mode)
        {
            _thxMode = mode;
            if (mode != ThxSpatialMode.Off) _lastNonOffThxMode = mode;
            if (mode != ThxSpatialMode.Off && _thxDetected)
            {
                _surroundMode = SurroundEngineMode.ThxSpatial;
                _effectsBypass = false;
            }

            // Distinctive, studio-balanced, zero-mud presets per THX Spatial Mode:
            switch (mode)
            {
                case ThxSpatialMode.Competitive:
                    // Footsteps & pinpoint FPS clarity: tight bass cut, hyper-sharp 2k-6kHz cues, dry SmallBooth
                    _roomSize = SpatialRoomSize.SmallBooth;
                    _thxStageWidth = ThxStageWidth.Close;
                    _spatialWidthPct = 45;
                    _thxBassBoostPct = 0;
                    _thxVoiceClarityPct = 75;
                    _overdriveEnabled = true;
                    _overdriveMode = SmartAmpOverdriveMode.Custom;
                    _overdriveGainPct = 45;
                    _hiResBassDb = -3.5; _hiResMidDb = 2.5; _hiResTrebleDb = 3.5; _spectralTiltDb = 1.5;
                    LoadEqPresetValues(ThxEqPreset.Game);
                    _eqPreset = ThxEqPreset.Game;
                    break;
                case ThxSpatialMode.Environmental:
                    // Expansive 3D spatial immersion: wide Theater/Arena stage, full tight bass & sparkling highs
                    _roomSize = SpatialRoomSize.Theater;
                    _thxStageWidth = ThxStageWidth.Wide;
                    _spatialWidthPct = 95;
                    _thxBassBoostPct = 35;
                    _thxVoiceClarityPct = 35;
                    _overdriveEnabled = true;
                    _overdriveMode = SmartAmpOverdriveMode.Custom;
                    _overdriveGainPct = 45;
                    _hiResBassDb = 1.5; _hiResMidDb = 1.0; _hiResTrebleDb = 2.0; _spectralTiltDb = 0.5;
                    LoadEqPresetValues(ThxEqPreset.Music);
                    _eqPreset = ThxEqPreset.Custom;
                    break;
                case ThxSpatialMode.Movie:
                    // Cinema impact with crisp center dialogue, deep tight punch, and Theater surround hall
                    _roomSize = SpatialRoomSize.Theater;
                    _thxStageWidth = ThxStageWidth.Wide;
                    _spatialWidthPct = 90;
                    _thxBassBoostPct = 45;
                    _thxVoiceClarityPct = 50;
                    _overdriveEnabled = true;
                    _overdriveMode = SmartAmpOverdriveMode.MovieMusicBoost;
                    _overdriveGainPct = 60;
                    _hiResBassDb = 2.0; _hiResMidDb = 2.0; _hiResTrebleDb = 1.5; _spectralTiltDb = 0.0;
                    LoadEqPresetValues(ThxEqPreset.Movie);
                    _eqPreset = ThxEqPreset.Movie;
                    break;
                case ThxSpatialMode.Music:
                    // Pure Audiophile Studio Clarity: crisp studio stage, tight 63 Hz punch, open vocals, silky air
                    _roomSize = SpatialRoomSize.Studio;
                    _thxStageWidth = ThxStageWidth.Normal;
                    _spatialWidthPct = 65;
                    _thxBassBoostPct = 20;
                    _thxVoiceClarityPct = 30;
                    _overdriveEnabled = false;
                    _overdriveMode = SmartAmpOverdriveMode.Off;
                    _overdriveGainPct = 0;
                    _hiResBassDb = 0.0; _hiResMidDb = 0.5; _hiResTrebleDb = 1.0; _spectralTiltDb = 0.5;
                    LoadEqPresetValues(ThxEqPreset.Music);
                    _eqPreset = ThxEqPreset.Music;
                    break;
                case ThxSpatialMode.Voice:
                    // Broadcast vocal clarity: deep bass roll-off + dominant articulate speech focus
                    _roomSize = SpatialRoomSize.SmallBooth;
                    _thxStageWidth = ThxStageWidth.Close;
                    _spatialWidthPct = 30;
                    _thxBassBoostPct = 0;
                    _thxVoiceClarityPct = 85;
                    _overdriveEnabled = true;
                    _overdriveMode = SmartAmpOverdriveMode.Custom;
                    _overdriveGainPct = 50;
                    _hiResBassDb = -7.0; _hiResMidDb = 5.0; _hiResTrebleDb = 1.5; _spectralTiltDb = 1.0;
                    LoadEqPresetValues(ThxEqPreset.Voice);
                    _eqPreset = ThxEqPreset.Voice;
                    break;
                case ThxSpatialMode.Off:
                    _surroundMode = SurroundEngineMode.StereoOff;
                    _roomSize = SpatialRoomSize.Studio;
                    _thxStageWidth = ThxStageWidth.Normal;
                    _spatialWidthPct = 50;
                    _thxBassBoostPct = 0;
                    _thxVoiceClarityPct = 0;
                    _overdriveEnabled = false;
                    _overdriveMode = SmartAmpOverdriveMode.Off;
                    _overdriveGainPct = 0;
                    _hiResBassDb = 0.0; _hiResMidDb = 0.0; _hiResTrebleDb = 0.0; _spectralTiltDb = 0.0;
                    LoadEqPresetValues(ThxEqPreset.Flat);
                    _eqPreset = ThxEqPreset.Flat;
                    break;
            }
            ApplyHardwareApoProfile();
            Log(string.Format("THX Spatial Mode -> {0} | {1}", mode, _lastHardwareApoSyncStatus), false);
        }

        public void ApplyPureClarityReference()
        {
            _effectsBypass = false;
            _surroundMode = SurroundEngineMode.StereoOff;
            _thxMode = ThxSpatialMode.Off;
            _roomSize = SpatialRoomSize.Studio;
            _thxStageWidth = ThxStageWidth.Normal;
            _spatialWidthPct = 55;
            _thxBassBoostPct = 15;
            _thxVoiceClarityPct = 25;
            _thxSoundNorm = false;
            _overdriveEnabled = false;
            _overdriveMode = SmartAmpOverdriveMode.Off;
            _overdriveGainPct = 0;
            _overdriveAntiDistort = true;
            _hiResBassDb = 0.0;
            _hiResMidDb = 0.5;
            _hiResTrebleDb = 1.0;
            _spectralTiltDb = 0.5;
            _eqEnabled = true;
            _eqPreset = ThxEqPreset.Music;
            LoadEqPresetValues(ThxEqPreset.Music);
            ApplyHardwareApoProfile();
            Log("Applied Pure Clarity Studio Reference profile", false);
        }

        public void SetThxSpatialEnabled(bool enabled)
        {
            if (enabled)
            {
                ThxSpatialMode target = _lastNonOffThxMode != ThxSpatialMode.Off ? _lastNonOffThxMode : ThxSpatialMode.Environmental;
                ApplyThxMode(target);
            }
            else
            {
                _thxMode = ThxSpatialMode.Off;
                ApplyHardwareApoProfile();
                Log("THX Spatial 3D Processing -> OFF (Stereo through THX APO) | " + _lastHardwareApoSyncStatus, false);
            }
        }

        public void SetEqEnabled(bool enabled)
        {
            _eqEnabled = enabled;
            ApplyHardwareApoProfile();
            Log("Hardware Tone & 10-Band EQ -> " + (enabled ? "ON" : "OFF") + " | " + _lastHardwareApoSyncStatus, false);
        }

        public void ApplyEqPreset(ThxEqPreset preset)
        {
            _eqPreset = preset;
            _eqEnabled = true;
            LoadEqPresetValues(preset);
            ApplyHardwareApoProfile();
            Log("10-Band Graphic Equalizer -> " + preset, false);
        }

        public void SetEqBand(int bandIndex, double db)
        {
            if (bandIndex < 0 || bandIndex >= 10) return;
            _eqBands10[bandIndex] = ClampEqDb(db);
            _eqPreset = ThxEqPreset.Custom;
            _eqEnabled = true;
            ApplyHardwareApoProfile();
        }

        private double _lastHeadroomShiftDb;
        public double LastHeadroomShiftDb { get { return _lastHeadroomShiftDb; } }

        private void LoadEqPresetValues(ThxEqPreset preset)
        {
            // Pure, unmistakably distinctive audiophile curves:
            // Tight punchy 63 Hz kick, clean 125-250 Hz anti-mud valley, open natural vocals, crystalline highs.
            double[] vals;
            switch (preset)
            {
                case ThxEqPreset.Game:
                    vals = new double[] { -5.5, -2.5, -3.0, -2.5, 2.0, 4.5, 6.5, 7.5, 5.5, 3.5 };
                    break;
                case ThxEqPreset.Movie:
                    vals = new double[] { 4.0, 6.5, -0.5, -2.5, 1.5, 4.0, 4.5, 4.0, 5.0, 5.0 };
                    break;
                case ThxEqPreset.Music:
                    vals = new double[] { 1.0, 5.0, -1.5, -3.0, 1.0, 2.5, 3.5, 4.0, 5.5, 6.0 };
                    break;
                case ThxEqPreset.Voice:
                    vals = new double[] { -11.0, -9.0, -6.0, -3.0, 4.0, 7.5, 6.5, 4.0, 1.5, -1.0 };
                    break;
                case ThxEqPreset.BassBoost:
                    vals = new double[] { 4.0, 9.0, -1.0, -4.0, 0.5, 2.0, 3.0, 3.5, 5.0, 4.5 };
                    break;
                case ThxEqPreset.Flat:
                case ThxEqPreset.Default:
                default:
                    vals = new double[10];
                    break;
            }
            Array.Copy(vals, _eqBands10, 10);
        }

        public double EvaluateEq10AtFrequency(double freqHz)
        {
            return ClampEqDb(EvaluateRawEqAtFrequency(freqHz));
        }

        private double EvaluateRawEqAtFrequency(double freqHz)
        {
            if (_effectsBypass) return 0.0;

            double eqVal = 0.0;
            if (_eqEnabled)
            {
                if (freqHz <= Eq10BandHz[0]) eqVal = _eqBands10[0];
                else if (freqHz >= Eq10BandHz[9]) eqVal = _eqBands10[9];
                else
                {
                    double logF = Math.Log10(freqHz);
                    for (int i = 0; i < 9; i++)
                    {
                        if (freqHz >= Eq10BandHz[i] && freqHz <= Eq10BandHz[i + 1])
                        {
                            double t = (logF - Math.Log10(Eq10BandHz[i])) / (Math.Log10(Eq10BandHz[i + 1]) - Math.Log10(Eq10BandHz[i]));
                            eqVal = _eqBands10[i] + t * (_eqBands10[i + 1] - _eqBands10[i]);
                            break;
                        }
                    }
                }

                // 1. PURE TIGHT PUNCHY BASS: focused 48–82 Hz physical kick/bass snap with restrained
                //    sub-38 Hz (eliminates intermodulation mud), zero boost above 115 Hz, and a surgical
                //    220 Hz clarity pocket so bass stays fast, dry, and completely separated from vocals.
                double bassGain = _hiResBassDb * 0.92;
                if (Math.Abs(bassGain) > 0.01 && freqHz <= 125.0)
                {
                    double w;
                    if (freqHz < 42.0)
                    {
                        double st = Math.Max(0.0, Math.Min(1.0, (Math.Log10(Math.Max(20.0, freqHz)) - Math.Log10(20.0)) / (Math.Log10(42.0) - Math.Log10(20.0))));
                        w = 0.35 + 0.65 * st;
                    }
                    else if (freqHz <= 78.0)
                    {
                        w = 1.0;
                    }
                    else
                    {
                        w = 0.5 * (1.0 + Math.Cos(Math.PI * (Math.Log10(freqHz) - Math.Log10(78.0)) / (Math.Log10(125.0) - Math.Log10(78.0))));
                    }
                    eqVal += bassGain * w;
                }
                if (bassGain > 0.5 && freqHz >= 135.0 && freqHz <= 340.0)
                {
                    double md = Math.Abs(Math.Log10(freqHz) - Math.Log10(220.0)) / 0.19;
                    if (md < 1.0) eqVal -= Math.Min(3.8, bassGain * 0.38) * (0.5 * (1.0 + Math.Cos(Math.PI * md)));
                }

                // 2. FULL TRANSPARENT MIDRANGE: centered at 1100 Hz (400 Hz – 3800 Hz), cleanly above the 220 Hz mud zone
                if (Math.Abs(_hiResMidDb) > 0.01 && freqHz >= 380.0 && freqHz <= 4000.0)
                {
                    double dist = Math.Abs(Math.Log10(freqHz) - Math.Log10(1100.0)) / 0.50;
                    if (dist < 1.0)
                    {
                        double w = 0.5 * (1.0 + Math.Cos(Math.PI * dist));
                        eqVal += (_hiResMidDb * 1.15) * w;
                    }
                }

                // 3. CRYSTALLINE HI-FI HIGHS SHELF: airy open presence from 2.8 kHz to 20 kHz
                if (Math.Abs(_hiResTrebleDb) > 0.01 && freqHz >= 2600.0)
                {
                    double w = freqHz >= 7000.0 ? 1.0 : 0.5 * (1.0 - Math.Cos(Math.PI * (Math.Log10(freqHz) - Math.Log10(2600.0)) / (Math.Log10(7000.0) - Math.Log10(2600.0))));
                    eqVal += (_hiResTrebleDb * 1.15) * w;
                }

                // 4. MASTER SPECTRAL TILT (-6 to +6 dB): tilts spectrum around 1 kHz pivot (warm <-> bright)
                if (Math.Abs(_spectralTiltDb) > 0.01)
                {
                    double logPivot = (Math.Log10(Math.Max(20.0, freqHz)) - Math.Log10(1000.0)) / 1.4;
                    eqVal += (_spectralTiltDb * 1.15) * Math.Max(-1.0, Math.Min(1.0, logPivot));
                }
            }

            // PURE ZERO-MUD VOLUME BOOST (Clean Broadband Preamp with Anti-Mud Contour):
            // Lifts mids & highs cleanly (+6.5 to +8.0 dB) and tight 63 Hz kick (+4.5 dB) while restraining
            // sub-35 Hz flop (+2.0 dB) and 130-280 Hz mud (+1.5 dB) so louder = cleaner, never boomy!
            if (_overdriveEnabled && _overdriveGainPct > 0)
            {
                double boostNorm = Math.Max(0.0, Math.Min(1.0, _overdriveGainPct / 100.0));
                double bandLift;
                if (freqHz < 38.0)
                    bandLift = 2.0 + 2.5 * Math.Max(0.0, (freqHz - 20.0) / 18.0);
                else if (freqHz <= 85.0)
                    bandLift = 4.8;
                else if (freqHz <= 320.0)
                {
                    // Deep anti-mud trough centered at 200 Hz keeps Volume Boost crystal-clear and boxy-free
                    double mudBell = Math.Abs(Math.Log10(freqHz) - Math.Log10(200.0)) / 0.24;
                    double dip = mudBell < 1.0 ? 0.5 * (1.0 + Math.Cos(Math.PI * mudBell)) : 0.0;
                    bandLift = 5.6 - 4.0 * dip; // drops to +1.6 dB at 200 Hz
                }
                else
                {
                    bandLift = 6.8;
                }
                eqVal += boostNorm * bandLift;

                // Subtle vocal clarity (+1.2 dB @ 2.2 kHz) and crystalline air (+1.2 dB @ 8-16 kHz)
                double odPres = Math.Abs(Math.Log10(Math.Max(20.0, freqHz)) - Math.Log10(2200.0)) / 0.36;
                if (odPres < 1.0) eqVal += boostNorm * 1.2 * (0.5 * (1.0 + Math.Cos(Math.PI * odPres)));
                if (freqHz >= 5500.0)
                {
                    double aw = freqHz >= 9500.0 ? 1.0 : (freqHz - 5500.0) / 4000.0;
                    eqVal += boostNorm * 1.2 * aw;
                }
            }

            // Dedicated Deep Bass dial: surgical tight 62 Hz punch ONLY (zero 125-250 Hz mud bleed!)
            if (_thxBassBoostPct > 0 && freqHz <= 340.0)
            {
                double bScale = _thxBassBoostPct / 100.0;
                if (freqHz <= 115.0)
                {
                    double bw;
                    if (freqHz < 42.0)
                    {
                        double st = Math.Max(0.0, Math.Min(1.0, (Math.Log10(Math.Max(20.0, freqHz)) - Math.Log10(20.0)) / (Math.Log10(42.0) - Math.Log10(20.0))));
                        bw = 0.30 + 0.70 * st;
                    }
                    else if (freqHz <= 75.0)
                    {
                        bw = 1.0;
                    }
                    else
                    {
                        bw = 0.5 * (1.0 + Math.Cos(Math.PI * (Math.Log10(freqHz) - Math.Log10(75.0)) / (Math.Log10(115.0) - Math.Log10(75.0))));
                    }
                    eqVal += bScale * 3.8 * bw;
                }
                double pd = Math.Abs(Math.Log10(Math.Max(20.0, freqHz)) - Math.Log10(62.0)) / 0.13;
                if (pd < 1.0) eqVal += bScale * 1.6 * (0.5 * (1.0 + Math.Cos(Math.PI * pd)));
                // Active 215 Hz mud-clearing notch guarantees bass boost stays crisp & transparent
                double md = Math.Abs(Math.Log10(Math.Max(20.0, freqHz)) - Math.Log10(215.0)) / 0.18;
                if (md < 1.0) eqVal -= bScale * 2.8 * (0.5 * (1.0 + Math.Cos(Math.PI * md)));
            }
            if (_thxVoiceClarityPct > 0 && freqHz >= 650.0 && freqHz <= 18000.0)
            {
                double vScale = _thxVoiceClarityPct / 100.0;
                if (freqHz <= 4200.0)
                {
                    double vd = Math.Abs(Math.Log10(freqHz) - Math.Log10(1800.0)) / 0.42;
                    if (vd < 1.0) eqVal += vScale * 4.2 * (0.5 * (1.0 + Math.Cos(Math.PI * vd)));
                }
                // High-fidelity air & harmonic detail above 7 kHz
                if (freqHz >= 6500.0)
                {
                    double aw = freqHz >= 12000.0 ? 1.0 : (freqHz - 6500.0) / 5500.0;
                    eqVal += vScale * 2.6 * aw;
                }
            }
            // Spatial Engine & Width air contour: gives Windows Sonic / THX / Wide stage crisp, airy 3D separation vs Stereo Direct
            if (_surroundMode != SurroundEngineMode.StereoOff && freqHz >= 4000.0)
            {
                double wNorm = Math.Max(0.0, Math.Min(1.0, (_spatialWidthPct - 40.0) / 60.0));
                double air = freqHz >= 10000.0 ? 1.0 : (freqHz - 4000.0) / 6000.0;
                eqVal += (0.8 + wNorm * 1.4) * air;
            }

            // Delicate 3.5 kHz sibilance/harshness guard preserves silky hi-fi treble without ear fatigue
            if (_hiResTrebleDb > 3.5 && freqHz >= 2800.0 && freqHz <= 4400.0)
            {
                double sd = Math.Abs(Math.Log10(freqHz) - Math.Log10(3500.0)) / 0.10;
                if (sd < 1.0) eqVal -= Math.Min(1.4, (_hiResTrebleDb - 3.5) * 0.24) * (0.5 * (1.0 + Math.Cos(Math.PI * sd)));
            }

            return eqVal;
        }

        public double[] ComputeProtectedEq31(bool useHeadphones)
        {
            double[] eq31 = new double[31];
            if (_effectsBypass)
            {
                _lastHeadroomShiftDb = 0.0;
                return eq31;
            }

            double vol = Math.Max(0.0, Math.Min(1.0, (double)_lastMasterVol));
            // Smart loudness-adaptive ceiling: full +11.0 dB headroom up to 75% volume so presets & Volume Boost
            // hit with full impact (never dragging bass/mids negative!), gliding smoothly to +5.0 dB at 100% vol
            // with per-band soft-knee Tanh peak protection so loud listening stays punchy with ZERO clipping.
            double ceiling = !_overdriveAntiDistort ? 12.0
                : (vol <= 0.75 ? 11.0 : (11.0 - 6.0 * ((vol - 0.75) / 0.25))); // +11.0 dB <=75% -> +5.0 dB @ 100%

            double maxPeak = -99.0;
            for (int i = 0; i < 31; i++)
            {
                double v = EvaluateRawEqAtFrequency(Thx31BandHz[i]);

                // Headphone vs Speaker acoustic tailoring:
                // Headphones keep deep sub-35 Hz extension; Speakers guard micro-driver sub-42 Hz excursion at high vol
                if (useHeadphones && Thx31BandHz[i] <= 40.0 && _eqEnabled)
                    v += 1.0;
                else if (_overdriveAntiDistort && !useHeadphones && vol > 0.75 && Thx31BandHz[i] < 45.0 && v > 0.0)
                {
                    double volFactor = Math.Min(1.0, (vol - 0.75) / 0.25);
                    double freqFactor = (45.0 - Thx31BandHz[i]) / 25.0;
                    v -= Math.Min(v, 4.0 * volFactor * Math.Max(0.0, Math.Min(1.0, freqFactor)));
                }

                // Soft-knee saturation above +/-10.5 dB prevents abrupt digital shelf clipping
                if (v > 10.5) v = 10.5 + Math.Tanh((v - 10.5) / 3.0) * 1.5;
                else if (v < -10.5) v = -10.5 - Math.Tanh((-v - 10.5) / 3.0) * 1.5;

                eq31[i] = v;
                if (v > maxPeak) maxPeak = v;
            }

            // Gentle bounded headroom shift (capped at 2.5 dB max so a single treble peak NEVER drags bass/mids negative!)
            // plus smooth per-band Tanh ceiling above `ceiling` guarantees zero clipping while preserving full Volume Boost!
            double shift = 0.0;
            if (_overdriveAntiDistort && maxPeak > ceiling)
                shift = Math.Min(2.5, (maxPeak - ceiling) * 0.5);
            _lastHeadroomShiftDb = Math.Round(shift, 1);

            for (int i = 0; i < 31; i++)
            {
                double v = eq31[i] - shift;
                if (_overdriveAntiDistort && v > ceiling - 1.0)
                    v = (ceiling - 1.0) + Math.Tanh((v - (ceiling - 1.0)) / 2.2) * 1.0;
                eq31[i] = Math.Round(Math.Max(-12.0, Math.Min(12.0, v)), 2);
            }
            return eq31;
        }

        private float[] ComputeProtectedEq31Float(bool useHeadphones)
        {
            double[] d = ComputeProtectedEq31(useHeadphones);
            float[] f = new float[31];
            for (int i = 0; i < 31; i++) f[i] = (float)d[i];
            return f;
        }

        private int ComputeEffectiveBassBoostPct()
        {
            if (_effectsBypass) return 0;
            return Math.Max(0, Math.Min(100, _thxBassBoostPct));
        }

        private int ComputeEffectiveDialogPct()
        {
            if (_effectsBypass) return 0;
            return Math.Max(0, Math.Min(100, _thxVoiceClarityPct));
        }

        private static double ClampEqDb(double v) { return Math.Max(-12.0, Math.Min(12.0, Math.Round(v, 1))); }
        private static double ClampHiResDb(double v) { return Math.Max(-12.0, Math.Min(12.0, Math.Round(v, 1))); }

        public void SetVolumeBoost(bool enabled, int levelPct, bool antiDistort)
        {
            _overdriveEnabled = enabled;
            _overdriveGainPct = Math.Max(0, Math.Min(100, levelPct));
            _overdriveAntiDistort = antiDistort;
            _overdriveMode = enabled ? SmartAmpOverdriveMode.Custom : SmartAmpOverdriveMode.Off;
            ApplyHardwareApoProfile();
        }

        public void SetOverdriveDetails(bool enabled, int gainPct, int bassPunchPct, int subPct, bool antiDistort)
        {
            _overdriveEnabled = enabled;
            _overdriveGainPct = Math.Max(0, Math.Min(100, gainPct));
            _overdriveBassPunchPct = Math.Max(0, Math.Min(100, bassPunchPct));
            _overdriveSubwooferPct = Math.Max(0, Math.Min(100, subPct));
            _overdriveAntiDistort = antiDistort;
            _overdriveMode = enabled ? SmartAmpOverdriveMode.Custom : SmartAmpOverdriveMode.Off;
            ApplyHardwareApoProfile();
        }

        public void ApplyOverdriveMode(SmartAmpOverdriveMode mode)
        {
            _overdriveMode = mode;
            _overdriveEnabled = mode != SmartAmpOverdriveMode.Off;
            if (mode == SmartAmpOverdriveMode.Off) { _overdriveGainPct = 0; _overdriveBassPunchPct = 0; _overdriveSubwooferPct = 0; }
            else if (mode == SmartAmpOverdriveMode.BalancedLoudness) { _overdriveGainPct = 55; _overdriveBassPunchPct = 50; _overdriveSubwooferPct = 55; }
            else if (mode == SmartAmpOverdriveMode.MovieMusicBoost) { _overdriveGainPct = 80; _overdriveBassPunchPct = 75; _overdriveSubwooferPct = 80; }
            else if (mode == SmartAmpOverdriveMode.MaxSmartAmp) { _overdriveGainPct = 100; _overdriveBassPunchPct = 95; _overdriveSubwooferPct = 100; }
            ApplyHardwareApoProfile();
        }

        public void SetThxEnhancements(int bassBoostPct, int voiceClarityPct, bool soundNorm, ThxStageWidth stageWidth)
        {
            _thxBassBoostPct = Math.Max(0, Math.Min(100, bassBoostPct));
            _thxVoiceClarityPct = Math.Max(0, Math.Min(100, voiceClarityPct));
            _thxSoundNorm = soundNorm;
            _thxStageWidth = stageWidth;
            ApplyHardwareApoProfile();
        }

        public void SetSpatialEffects(SpatialRoomSize room, DynamicRangeMode dynRange, int spatialWidthPct, bool headphoneOpt, bool bypass)
        {
            _roomSize = room;
            _dynamicRange = dynRange;
            _spatialWidthPct = Math.Max(0, Math.Min(100, spatialWidthPct));
            _headphoneOpt = headphoneOpt;
            _effectsBypass = bypass;
            ApplyHardwareApoProfile();
        }

        public void SetHiResTone(double bassDb, double midDb, double trebleDb)
        {
            _hiResBassDb = ClampHiResDb(bassDb);
            _hiResMidDb = ClampHiResDb(midDb);
            _hiResTrebleDb = ClampHiResDb(trebleDb);
            ApplyHardwareApoProfile();
        }

        public void SetSpectralTilt(double tiltDb)
        {
            _spectralTiltDb = Math.Max(-6.0, Math.Min(6.0, Math.Round(tiltDb, 1)));
            ApplyHardwareApoProfile();
        }

        public void SetReverbDecayFactor(double factor)
        {
            _reverbDecayFactor = Math.Max(0.5, Math.Min(2.5, Math.Round(factor, 2)));
            ApplyHardwareApoProfile();
        }

        private int ComputeHardwareDrcLevel()
        {
            if (_effectsBypass) return 0;
            int drc = _overdriveEnabled ? _overdriveGainPct : 0;
            if (_thxSoundNorm) drc = Math.Max(drc, 50);
            if (_dynamicRange == DynamicRangeMode.Light) drc = Math.Max(drc, 35);
            else if (_dynamicRange == DynamicRangeMode.NightMode) drc = Math.Max(drc, 85);
            if (_overdriveAntiDistort)
            {
                int volCap = _lastMasterVol > 0.72f
                    ? (int)Math.Round(94.0 - 22.0 * Math.Min(1.0, (_lastMasterVol - 0.72) / 0.28))
                    : 94;
                if (drc > volCap) drc = volCap;
            }
            return Math.Max(0, Math.Min(100, drc));
        }

        public static void OpenWindowsSpatialSettings()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("ms-settings:sound");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }

        public static void OpenThxSpatialApp()
        {
            try
            {
                string appUserModelId = FindInstalledUwpAppId("THX");
                if (!string.IsNullOrEmpty(appUserModelId))
                {
                    ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + appUserModelId);
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    return;
                }
            }
            catch { }
            OpenWindowsSpatialSettings();
        }

        private static string FindInstalledUwpAppId(string nameFragment)
        {
            try
            {
                using (RegistryKey apps = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                {
                    if (apps != null)
                    {
                        foreach (string pkg in apps.GetSubKeyNames())
                        {
                            if (pkg.IndexOf(nameFragment, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            using (RegistryKey pkgKey = apps.OpenSubKey(pkg))
                            {
                                if (pkgKey == null) continue;
                                int idx = pkg.IndexOf('_');
                                int lastIdx = pkg.LastIndexOf('_');
                                if (idx > 0 && lastIdx > idx)
                                {
                                    string pfn = pkg.Substring(0, idx) + pkg.Substring(lastIdx);
                                    return pfn + "!App";
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private void ReadExistingThxApoSequence()
        {
            if (_sequenceInitialized) return;
            _sequenceInitialized = true;
            try
            {
                foreach (Tuple<string, bool> ep in _cachedThxTargets)
                {
                    string guidPart = StripEndpointPrefix(ep.Item1);
                    using (RegistryKey pk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guidPart + @"\Properties"))
                    {
                        if (pk == null) continue;
                        string json = pk.GetValue("{" + FMTID_THX_APO.ToString() + "},6") as string;
                        if (!string.IsNullOrEmpty(json))
                        {
                            int idx = json.IndexOf("\"sequenceNumber\":", StringComparison.OrdinalIgnoreCase);
                            int skip = 17;
                            if (idx < 0) { idx = json.IndexOf("\"sequence\":", StringComparison.OrdinalIgnoreCase); skip = 11; }
                            if (idx >= 0)
                            {
                                string tail = json.Substring(idx + skip).Trim();
                                int end = 0;
                                while (end < tail.Length && char.IsDigit(tail[end])) end++;
                                uint seq;
                                if (end > 0 && uint.TryParse(tail.Substring(0, end), out seq))
                                    _thxApoSequenceNumber = Math.Max(_thxApoSequenceNumber, seq);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private string GetThxPresetDisplayName()
        {
            if (_effectsBypass || _surroundMode == SurroundEngineMode.StereoOff) return "Stereo Direct";
            switch (_thxMode)
            {
                case ThxSpatialMode.Competitive: return "Competitive Mode";
                case ThxSpatialMode.Environmental: return "Environmental Mode";
                case ThxSpatialMode.Movie: return "Movie Mode";
                case ThxSpatialMode.Music: return "Music Mode";
                case ThxSpatialMode.Voice: return "Voice Mode";
                default: return _eqPreset == ThxEqPreset.Custom ? "Custom" : (_eqPreset + " Mode");
            }
        }

        private void ComputeRoomGeometry(out string roomName, out double[] dims, out double[] refl)
        {
            switch (_roomSize)
            {
                case SpatialRoomSize.SmallBooth:
                    roomName = "SmallBooth";
                    dims = new double[] { 4.5, 4.5, 3.2 };
                    refl = new double[] { 0.12, 0.12, 0.09, 0.10, 0.14, 0.10 };
                    break;
                case SpatialRoomSize.Theater:
                    roomName = "Theater";
                    dims = new double[] { 11.0, 13.0, 5.5 };
                    refl = new double[] { 0.24, 0.24, 0.18, 0.20, 0.26, 0.20 };
                    break;
                case SpatialRoomSize.Arena:
                    roomName = "Arena";
                    dims = new double[] { 17.0, 20.0, 8.0 };
                    refl = new double[] { 0.34, 0.34, 0.26, 0.28, 0.36, 0.28 };
                    break;
                default: // Studio: bone-dry mastering clarity (zero reverb wash or hollow comb filtering)
                    roomName = "Studio";
                    dims = new double[] { 6.5, 7.5, 3.8 };
                    refl = new double[] { 0.08, 0.08, 0.06, 0.07, 0.09, 0.07 };
                    break;
            }
        }

        private double[][] ComputeEmitterPositions()
        {
            double widthScale = 0.70 + (_spatialWidthPct / 100.0) * 0.60;
            double distScale = _thxStageWidth == ThxStageWidth.Close ? 0.82 : (_thxStageWidth == ThxStageWidth.Wide ? 1.18 : 1.0);
            double frontAz = Math.Round(Math.Min(75.0, Math.Max(30.0, 48.0 * widthScale)), 1);
            double sideAz = Math.Round(Math.Min(120.0, Math.Max(85.0, 100.0 * widthScale)), 1);
            double rearAz = Math.Round(Math.Min(160.0, Math.Max(130.0, 145.0 * widthScale)), 1);
            return new double[][]
            {
                new double[] {  frontAz,  0.5, Math.Round(0.68 * distScale, 2) },
                new double[] { -frontAz,  0.5, Math.Round(0.68 * distScale, 2) },
                new double[] {      0.0,  0.0, Math.Round(0.61 * distScale, 2) },
                new double[] {      0.0, -6.0, Math.Round(0.56 * distScale, 2) },
                new double[] {  -rearAz,  2.0, Math.Round(0.83 * distScale, 2) },
                new double[] {   rearAz,  2.0, Math.Round(0.83 * distScale, 2) },
                new double[] {  -sideAz,  2.0, Math.Round(0.76 * distScale, 2) },
                new double[] {   sideAz,  2.0, Math.Round(0.76 * distScale, 2) }
            };
        }

        public string BuildThxHardwareApoJson(bool useHeadphones)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            bool spatialOn = !_effectsBypass && _surroundMode == SurroundEngineMode.ThxSpatial && _thxMode != ThxSpatialMode.Off;
            // CRITICAL: THXOutAPO.dll only accepts "Loudspeakers8" or "Headphones5" for spatialProcessingMode!
            string procMode = useHeadphones ? "Headphones5" : "Loudspeakers8";
            string outDev = useHeadphones ? "Headphones" : "Speakers";
            string presetName = GetThxPresetDisplayName();

            double[] eq31 = ComputeProtectedEq31(useHeadphones);

            double tilt = Math.Round(_spectralTiltDb + (_hiResTrebleDb - _hiResBassDb) * 0.20, 2);
            // Keep THX internal bassBoost & dialog OFF so they NEVER double-stack mud on top of our clean 31-band EQ!
            int drcLevel = (!_effectsBypass && _overdriveEnabled) ? (int)Math.Round(ComputeHardwareDrcLevel() * 0.30) : 0;
            bool drcOn = drcLevel > 0;
            int bassVal = 0;
            bool bassOn = false;
            int dialogVal = (!_effectsBypass && _thxMode == ThxSpatialMode.Voice) ? ComputeEffectiveDialogPct() : 0;
            bool dialogOn = dialogVal > 0;

            double[][] em = ComputeEmitterPositions();
            string roomName; double[] dims; double[] refl;
            ComputeRoomGeometry(out roomName, out dims, out refl);

            float revFactor = (float)_reverbDecayFactor;
            bool revOn = spatialOn && (_reverbDecayFactor > 1.15 || _roomSize == SpatialRoomSize.Theater || _roomSize == SpatialRoomSize.Arena);

            StringBuilder sb = new StringBuilder(1024);
            sb.AppendFormat(ci, "{{\"sequenceNumber\":{0},\"spatialEnabled\":{1},\"hardwareId\":\"\",\"outputDevice\":\"{2}\",\"presetName\":\"{3}\",\"eqCurve\":[",
                _thxApoSequenceNumber, spatialOn ? "true" : "false", outDev, presetName);
            for (int i = 0; i < 31; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(eq31[i].ToString("0.##", ci));
            }
            sb.AppendFormat(ci, "],\"tilt\":{0:0.##},\"spatialProcessingMode\":\"{1}\",\"drcEnabled\":{2},\"drcLevel\":{3},\"emitterPositions\":{{",
                tilt, procMode, drcOn ? "true" : "false", drcLevel);
            string[] emNames = new string[] { "L", "R", "C", "Lfe1", "Rs", "Ls", "Rss", "Lss" };
            for (int i = 0; i < 8; i++)
            {
                if (i > 0) sb.Append(',');
                sb.AppendFormat(ci, "\"{0}\":[{1:0.##},{2:0.##},{3:0.##}]", emNames[i], em[i][0], em[i][1], em[i][2]);
            }
            sb.AppendFormat(ci, "}},\"room\":{{\"roomName\":\"{0}\",\"roomDimensions\":[{1:0.##},{2:0.##},{3:0.##}],\"roomReflectivity\":[{4:0.##},{5:0.##},{6:0.##},{7:0.##},{8:0.##},{9:0.##}]}},",
                roomName, dims[0], dims[1], dims[2], refl[0], refl[1], refl[2], refl[3], refl[4], refl[5]);
            sb.AppendFormat(ci, "\"bassBoostEnabled\":{0},\"bassBoost\":{1},\"dialogEnhancementEnabled\":{2},\"dialogEnhancement\":{3},",
                bassOn ? "true" : "false", bassVal,
                dialogOn ? "true" : "false", dialogVal);
            sb.AppendFormat(ci, "\"upmix\":{{\"upmix2p05p1\":{0},\"upmix5p15p1p4\":{1},\"upmix7p17p1p4\":{2}}},",
                spatialOn ? "true" : "false", spatialOn ? 1 : 0, spatialOn ? 1 : 0);
            sb.AppendFormat(ci, "\"Headphones5\":{{\"reverbTail\":{{\"enabled\":{0},\"factor\":{1:0.##},\"highShelfFrequency\":7500,\"highShelfGain\":0}}}}}}",
                revOn ? "true" : "false", revFactor);
            return sb.ToString();
        }

        public byte[] BuildThxHardwareApoProtobuf(bool useHeadphones)
        {
            bool spatialOn = !_effectsBypass && _surroundMode == SurroundEngineMode.ThxSpatial && _thxMode != ThxSpatialMode.Off;
            // CRITICAL: Always use valid THX processing modes ("Loudspeakers8" or "Headphones5")
            string procMode = useHeadphones ? "Headphones5" : "Loudspeakers8";
            string outDev = useHeadphones ? "Headphones" : "Speakers";
            string presetName = GetThxPresetDisplayName();

            double[] eq31 = ComputeProtectedEq31(useHeadphones);

            int drcLevel = (!_effectsBypass && _overdriveEnabled) ? (int)Math.Round(ComputeHardwareDrcLevel() * 0.30) : 0;
            bool drcOn = drcLevel > 0;
            int bassVal = 0;
            int dialogVal = (!_effectsBypass && _thxMode == ThxSpatialMode.Voice) ? ComputeEffectiveDialogPct() : 0;

            double[][] em = ComputeEmitterPositions();
            string roomName; double[] dims; double[] refl;
            ComputeRoomGeometry(out roomName, out dims, out refl);

            float revFactor = (float)_reverbDecayFactor;
            bool revOn = spatialOn && (_reverbDecayFactor > 1.15 || _roomSize == SpatialRoomSize.Theater || _roomSize == SpatialRoomSize.Arena);

            using (MemoryStream ms = new MemoryStream(700))
            {
                // Exact wire-compatible schema verified against live THXOutAPO.dll!
                // (Deliberately omits field 7 so protobuf-lite never hits a wire-type mismatch)
                PbWriteVarintField(ms, 1, _thxApoSequenceNumber);             // sequenceNumber
                PbWriteVarintField(ms, 2, spatialOn ? 1u : 0u);               // spatialEnabled
                PbWriteStringField(ms, 4, outDev);                            // outputDevice
                PbWriteStringField(ms, 5, presetName);                        // presetName
                PbWritePackedDoublesField(ms, 6, eq31);                       // eqCurve[31]
                PbWriteStringField(ms, 8, procMode);                          // spatialProcessingMode
                PbWriteVarintField(ms, 9, drcOn ? 1u : 0u);                   // drcEnabled
                if (drcOn) PbWriteDoubleField(ms, 10, drcLevel);              // drcLevel

                using (MemoryStream emMs = new MemoryStream(224))
                {
                    for (int i = 0; i < 8; i++) PbWritePackedDoublesField(emMs, i + 1, em[i]);
                    PbWriteBytesField(ms, 11, emMs.ToArray());
                }

                using (MemoryStream rmMs = new MemoryStream(112))
                {
                    PbWriteStringField(rmMs, 1, roomName);
                    PbWritePackedDoublesField(rmMs, 2, dims);
                    PbWritePackedDoublesField(rmMs, 3, refl);
                    PbWriteBytesField(ms, 12, rmMs.ToArray());
                }

                if (bassVal > 0) PbWriteDoubleField(ms, 13, bassVal);         // bassBoost
                if (dialogVal > 0) PbWriteDoubleField(ms, 14, dialogVal);     // dialogEnhancement

                using (MemoryStream upMs = new MemoryStream(16))
                {
                    uint u = spatialOn ? 1u : 0u;
                    PbWriteVarintField(upMs, 1, u);
                    PbWriteVarintField(upMs, 2, u);
                    PbWriteVarintField(upMs, 3, u);
                    PbWriteBytesField(ms, 15, upMs.ToArray());
                }

                using (MemoryStream hpMs = new MemoryStream(32))
                using (MemoryStream rtMs = new MemoryStream(24))
                {
                    if (revOn) PbWriteVarintField(rtMs, 1, 1u);
                    PbWriteFloatField(rtMs, 2, revFactor);
                    PbWriteBytesField(hpMs, 1, rtMs.ToArray());
                    PbWriteBytesField(ms, 16, hpMs.ToArray());
                }

                return ms.ToArray();
            }
        }

        private bool SignalThxApoUpdateEvent()
        {
            bool anySignaled = false;
            string[] eventNames = new string[] { @"Global\VSOutAPOParamUpdateEvent", @"Global\VSOutAPOVADUpdateEvent" };
            foreach (string evName in eventNames)
            {
                IntPtr h = OpenEvent(EVENT_MODIFY_STATE, false, evName);
                if (h != IntPtr.Zero)
                {
                    try
                    {
                        if (SetEvent(h)) anySignaled = true;
                    }
                    finally { CloseHandle(h); }
                }
            }
            _lastThxEventSignaled = anySignaled;
            return anySignaled;
        }

        private static byte[] BuildWindowsSpatialBlob(bool enable, Guid encoderGuid)
        {
            byte[] blob = new byte[64];
            blob[0] = 0x03; blob[1] = 0x00; blob[2] = 0x00; blob[3] = 0x5A;
            if (enable && encoderGuid != Guid.Empty)
            {
                blob[4] = 0x01;
                byte[] gb = encoderGuid.ToByteArray();
                Array.Copy(gb, 0, blob, 8, 16);
                Array.Copy(gb, 0, blob, 24, 16);
                blob[56] = 0x01;
            }
            return blob;
        }

        private Guid ResolveSpatialEncoderGuid(SurroundEngineMode mode)
        {
            Guid g;
            if (_discoveredSpatialEncoders.TryGetValue(mode, out g) && g != Guid.Empty) return g;
            switch (mode)
            {
                case SurroundEngineMode.WindowsSonic: return GUID_WINDOWS_SONIC;
                case SurroundEngineMode.DolbyAtmosHeadphones: return GUID_DOLBY_ATMOS_HP;
                case SurroundEngineMode.DolbyAtmosSpeakers: return GUID_DOLBY_ATMOS_SPK;
                case SurroundEngineMode.DtsSpatial: return _headphoneOpt ? GUID_DTS_HEADPHONE_X : GUID_DTS_VIRTUAL_X_SPK;
                default: return Guid.Empty;
            }
        }

        private int ApplyWindowsSpatialToDetectedSpeakers()
        {
            bool useWinSpatial = !_effectsBypass &&
                (_surroundMode == SurroundEngineMode.WindowsSonic ||
                 _surroundMode == SurroundEngineMode.DolbyAtmosSpeakers ||
                 _surroundMode == SurroundEngineMode.DolbyAtmosHeadphones ||
                 _surroundMode == SurroundEngineMode.DtsSpatial);

            Guid encGuid = useWinSpatial ? ResolveSpatialEncoderGuid(_surroundMode) : Guid.Empty;
            byte[] payload = BuildWindowsSpatialBlob(useWinSpatial, encGuid);

            PROPERTYKEY spKey = new PROPERTYKEY { fmtid = FMTID_SPATIAL_ACTIVE, pid = 2 };
            int written = 0;

            List<string> speakerIds = new List<string>();
            if (!string.IsNullOrEmpty(_activeDeviceId)) speakerIds.Add(_activeDeviceId);
            if (!string.IsNullOrEmpty(_linkedSpeakerDeviceId) && !ContainsIgnoreCase(speakerIds, _linkedSpeakerDeviceId))
                speakerIds.Add(_linkedSpeakerDeviceId);
            if (!string.IsNullOrEmpty(_primaryPhysicalSpeakerId) && !ContainsIgnoreCase(speakerIds, _primaryPhysicalSpeakerId))
                speakerIds.Add(_primaryPhysicalSpeakerId);

            IntPtr blobPtr = Marshal.AllocCoTaskMem(payload.Length);
            try
            {
                Marshal.Copy(payload, 0, blobPtr, payload.Length);
                PROPVARIANT pv = new PROPVARIANT { vt = VT_BLOB, blobSize = (uint)payload.Length, blobData = blobPtr };
                foreach (string epId in speakerIds)
                {
                    bool ok = TryPolicyConfigSetProperty(epId, false, ref spKey, ref pv);
                    if (TryPropertyStoreCommit(epId, ref spKey, ref pv)) ok = true;
                    if (ok) written++;
                }
            }
            finally { Marshal.FreeCoTaskMem(blobPtr); }

            // Ensure SysFx Audio Enhancements are ON when spatial FX are active
            if (useWinSpatial && !_sysFxEnabled)
            {
                PROPERTYKEY fxKey = new PROPERTYKEY { fmtid = FMTID_ENDPOINT_SYSFX, pid = 5 };
                PROPVARIANT fxOn = new PROPVARIANT { vt = VT_UI4, ulVal = 0u };
                foreach (string epId in speakerIds) TryPolicyConfigSetProperty(epId, true, ref fxKey, ref fxOn);
                _sysFxEnabled = true;
            }

            return written;
        }

        public double[] ComputeProtectedEq10(bool useHeadphones)
        {
            double[] eq31 = ComputeProtectedEq31(useHeadphones);
            double[] eq10 = new double[10];
            for (int i = 0; i < 10; i++)
                eq10[i] = eq31[Eq10ToThx31Indices[i]];
            return eq10;
        }

        public static byte[] BuildRealtekEq10Blob(double[] eq10Db)
        {
            byte[] blob = new byte[40];
            for (int i = 0; i < 10; i++)
            {
                double db = (eq10Db != null && i < eq10Db.Length) ? eq10Db[i] : 0.0;
                int centiDb = (int)Math.Round(Math.Max(-12.0, Math.Min(12.0, db)) * 100.0);
                byte[] b = BitConverter.GetBytes(centiDb);
                Buffer.BlockCopy(b, 0, blob, i * 4, 4);
            }
            return blob;
        }

        private static byte[] BuildInt32ArrayBlob(int[] values)
        {
            byte[] blob = new byte[values.Length * 4];
            Buffer.BlockCopy(values, 0, blob, 0, blob.Length);
            return blob;
        }

        public static byte[] BuildRealtekEaxRoomBlob(SpatialRoomSize room, double decayScale)
        {
            return BuildRealtekEaxRoomBlob(room, decayScale, 65, ThxStageWidth.Normal);
        }

        public static byte[] BuildRealtekEaxRoomBlob(SpatialRoomSize room, double decayScale, int spatialWidthPct, ThxStageWidth stageWidth)
        {
            // Exact 48-byte EAXLISTENERPROPERTIES layout verified in RtkMicUUn64.dll (RVA 0x750C0)
            // Tuned in millibels (0 = full, -1000 = -10 dB) for unmistakable, crystal-clear spatial & room contrast!
            int lRoom, lRoomHF, lReflections, lReverb;
            float flRoll = 0.0f, flDecay, flDecayHF, flReflDelay, flRevDelay, flEnvSize, flEnvDiff;
            uint dwEnv;

            double widthNorm = Math.Max(0.0, Math.Min(1.0, spatialWidthPct / 100.0));
            double distScale = stageWidth == ThxStageWidth.Close ? 0.72 : (stageWidth == ThxStageWidth.Wide ? 1.32 : 1.0);
            double dScale = Math.Max(0.45, Math.Min(2.2, decayScale * distScale * (0.72 + widthNorm * 0.58)));
            int widthGainMb = (int)Math.Round((widthNorm - 0.5) * 420.0) + (stageWidth == ThxStageWidth.Wide ? 140 : (stageWidth == ThxStageWidth.Close ? -180 : 0));

            switch (room)
            {
                case SpatialRoomSize.SmallBooth:
                    // Tight, intimate near-field booth (punchy early reflections, zero long tail)
                    lRoom = -580; lRoomHF = -350; flDecay = (float)(0.42 * dScale); flDecayHF = 0.78f;
                    lReflections = -220; flReflDelay = 0.005f; lReverb = -850; flRevDelay = 0.009f;
                    dwEnv = 2u; flEnvSize = 3.5f; flEnvDiff = 0.88f;
                    break;
                case SpatialRoomSize.Theater:
                    // Spacious, unmistakable cinema surround hall
                    lRoom = -260; lRoomHF = -300; flDecay = (float)(1.85 * dScale); flDecayHF = 0.72f;
                    lReflections = -100; flReflDelay = 0.018f; lReverb = -120; flRevDelay = 0.026f;
                    dwEnv = 6u; flEnvSize = 15.0f; flEnvDiff = 0.94f;
                    break;
                case SpatialRoomSize.Arena:
                    // Huge, unmistakable live stadium concert acoustics
                    lRoom = -100; lRoomHF = -380; flDecay = (float)(3.20 * dScale); flDecayHF = 0.62f;
                    lReflections = -40; flReflDelay = 0.026f; lReverb = 0; flRevDelay = 0.038f;
                    dwEnv = 9u; flEnvSize = 28.0f; flEnvDiff = 1.00f;
                    break;
                default: // Studio Spatial Stage (crisp wide 3D early reflections without cavernous wash)
                    lRoom = -440; lRoomHF = -280; flDecay = (float)(0.80 * dScale); flDecayHF = 0.84f;
                    lReflections = -140; flReflDelay = 0.011f; lReverb = -680; flRevDelay = 0.015f;
                    dwEnv = 4u; flEnvSize = 7.5f; flEnvDiff = 0.94f;
                    break;
            }

            lRoom = Math.Max(-2500, Math.Min(0, lRoom + widthGainMb));
            lReflections = Math.Max(-2500, Math.Min(1000, lReflections + (widthGainMb / 2)));
            lReverb = Math.Max(-2500, Math.Min(1000, lReverb + (widthGainMb / 2)));
            flDecay = Math.Max(0.15f, Math.Min(6.0f, flDecay));

            byte[] blob = new byte[48];
            Buffer.BlockCopy(BitConverter.GetBytes(lRoom), 0, blob, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(lRoomHF), 0, blob, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(flRoll), 0, blob, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(flDecay), 0, blob, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(flDecayHF), 0, blob, 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(lReflections), 0, blob, 20, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(flReflDelay), 0, blob, 24, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(lReverb), 0, blob, 28, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(flRevDelay), 0, blob, 32, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(dwEnv), 0, blob, 36, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(flEnvSize), 0, blob, 40, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(flEnvDiff), 0, blob, 44, 4);
            return blob;
        }

        private int ComputeMsHomeTheaterBassBoostDb(bool useHeadphones)
        {
            if (_effectsBypass) return 0;
            double[] eq10 = ComputeProtectedEq10(useHeadphones);
            double punchPeak = Math.Max(0.0, eq10[1]); // 63 Hz punch band (ignore 125 Hz upper-bass to avoid mud)
            double boost = punchPeak;
            if (_thxBassBoostPct > 0) boost = Math.Max(boost, (_thxBassBoostPct / 100.0) * 9.0);
            double cap = (_overdriveAntiDistort && _lastMasterVol > 0.72f) ? 9.0 : 12.0;
            int snapped = (int)(Math.Round(Math.Max(0.0, Math.Min(cap, boost)) / 3.0) * 3.0);
            return snapped;
        }

        private int ComputeMsLoudnessReleaseTime()
        {
            int drc = ComputeHardwareDrcLevel();
            // WMALFXGFXDSP release time: 2 (fastest / punchiest loudness) .. 7 (gentlest leveling)
            int rel = 7 - (int)Math.Round((drc / 100.0) * 5.0);
            return Math.Max(2, Math.Min(7, rel));
        }

        private static bool PolicySetUi4(IPolicyConfig pc, string epId, bool fxStore, Guid fmtid, uint pid, uint val)
        {
            PROPERTYKEY k = new PROPERTYKEY { fmtid = fmtid, pid = pid };
            PROPVARIANT pv = new PROPVARIANT { vt = VT_UI4, ulVal = val };
            return pc.SetPropertyValue(epId, fxStore ? 1 : 0, ref k, ref pv) == 0;
        }

        private static bool PolicySetI4(IPolicyConfig pc, string epId, bool fxStore, Guid fmtid, uint pid, int val)
        {
            PROPERTYKEY k = new PROPERTYKEY { fmtid = fmtid, pid = pid };
            PROPVARIANT pv = new PROPVARIANT { vt = VT_I4, lVal = val };
            return pc.SetPropertyValue(epId, fxStore ? 1 : 0, ref k, ref pv) == 0;
        }

        private static bool PolicySetBool(IPolicyConfig pc, string epId, bool fxStore, Guid fmtid, uint pid, bool val)
        {
            PROPERTYKEY k = new PROPERTYKEY { fmtid = fmtid, pid = pid };
            PROPVARIANT pv = new PROPVARIANT { vt = VT_BOOL, boolVal = (short)(val ? -1 : 0) };
            return pc.SetPropertyValue(epId, fxStore ? 1 : 0, ref k, ref pv) == 0;
        }

        private static bool PolicySetBlob(IPolicyConfig pc, string epId, bool fxStore, Guid fmtid, uint pid, byte[] data)
        {
            if (data == null || data.Length == 0) return false;
            IntPtr ptr = Marshal.AllocCoTaskMem(data.Length);
            try
            {
                Marshal.Copy(data, 0, ptr, data.Length);
                PROPERTYKEY k = new PROPERTYKEY { fmtid = fmtid, pid = pid };
                PROPVARIANT pv = new PROPVARIANT { vt = VT_BLOB, blobSize = (uint)data.Length, blobData = ptr };
                return pc.SetPropertyValue(epId, fxStore ? 1 : 0, ref k, ref pv) == 0;
            }
            finally { Marshal.FreeCoTaskMem(ptr); }
        }

        private bool PushLiveToRealtekApo(IPolicyConfig pc, string epId, bool useHp, out double[] pushedEq10)
        {
            pushedEq10 = ComputeProtectedEq10(useHp);
            if (pc == null || string.IsNullOrEmpty(epId)) return false;

            bool hasAnyNonZeroEq = false;
            for (int i = 0; i < 10; i++) if (Math.Abs(pushedEq10[i]) >= 0.05) { hasAnyNonZeroEq = true; break; }
            bool eqOn = !_effectsBypass && (_eqEnabled || hasAnyNonZeroEq);

            byte[] freqsBlob = BuildInt32ArrayBlob(RealtekEqDefaultFreqsHz);
            byte[] bwBlob = BuildInt32ArrayBlob(RealtekEqDefaultBwHz);
            byte[] eqBlob = BuildRealtekEq10Blob(pushedEq10);

            bool ok = false;
            if (PolicySetBlob(pc, epId, true, FMTID_REALTEK_APO_FX, 7, freqsBlob)) ok = true;
            if (PolicySetBlob(pc, epId, true, FMTID_REALTEK_APO_FX, 8, bwBlob)) ok = true;
            if (PolicySetBlob(pc, epId, true, FMTID_REALTEK_APO_FX, 6, eqBlob)) ok = true;
            if (PolicySetUi4(pc, epId, true, FMTID_REALTEK_APO_FX, 5, eqOn ? 1u : 0u)) ok = true;

            int drc = ComputeHardwareDrcLevel();
            bool loudOn = !_effectsBypass && (drc > 0 || _thxSoundNorm);
            PolicySetUi4(pc, epId, true, FMTID_REALTEK_APO_FX, 9, loudOn ? 1u : 0u);
            PolicySetBool(pc, epId, true, FMTID_MS_LOUDNESS_ENABLE, 2, loudOn);
            if (loudOn) PolicySetI4(pc, epId, true, FMTID_MS_LOUDNESS_RELEASE, 2, drc > 0 ? ComputeMsLoudnessReleaseTime() : 6);

            bool spatialActive = !_effectsBypass && _surroundMode != SurroundEngineMode.StereoOff;
            // Stereo Direct = bone-dry (EAX OFF) unless user explicitly picks SmallBooth/Theater/Arena.
            // Spatial Engine ON (Windows Sonic / THX / Dolby / DTS) engages live Realtek 3D Spatial Stage (EAX ON)
            // dynamically shaped by Room Size + Spatial Width dial + Stage Distance for unmistakably clear 3D contrast!
            bool envOn = !_effectsBypass && (_roomSize != SpatialRoomSize.Studio || spatialActive);
            if (envOn)
            {
                SpatialRoomSize effRoom = _roomSize;
                byte[] eaxBlob = BuildRealtekEaxRoomBlob(effRoom, _reverbDecayFactor, _spatialWidthPct, _thxStageWidth);
                PolicySetBlob(pc, epId, true, FMTID_REALTEK_APO_FX, 2, eaxBlob);
            }
            PolicySetUi4(pc, epId, true, FMTID_REALTEK_APO_FX, 1, envOn ? 1u : 0u);
            return ok;
        }

        private bool PushLiveToMicrosoftHomeTheaterApo(IPolicyConfig pc, string epId, bool useHp, out int pushedBassDb, out bool pushedLoudOn, out bool pushedVirtOn)
        {
            pushedBassDb = ComputeMsHomeTheaterBassBoostDb(useHp);
            int drc = ComputeHardwareDrcLevel();
            pushedLoudOn = !_effectsBypass && (drc > 0 || _thxSoundNorm);
            bool spatialActive = !_effectsBypass && _surroundMode != SurroundEngineMode.StereoOff;
            pushedVirtOn = spatialActive || (!_effectsBypass && _surroundVirtualizer && (_spatialWidthPct >= 75));

            if (pc == null || string.IsNullOrEmpty(epId)) return false;
            bool ok = false;

            bool bassOn = !_effectsBypass && pushedBassDb > 0;
            // Tight 60 Hz crossover keeps Microsoft Home Theater bass punchy without 120-240 Hz mud
            if (PolicySetI4(pc, epId, true, FMTID_MS_BASS_BOOST_FREQ, 2, 60)) ok = true;
            if (PolicySetI4(pc, epId, true, FMTID_MS_BASS_BOOST_LEVEL, 2, bassOn ? pushedBassDb : 0)) ok = true;
            if (PolicySetBool(pc, epId, true, FMTID_MS_BASS_BOOST_ENABLE, 2, bassOn)) ok = true;

            if (PolicySetI4(pc, epId, true, FMTID_MS_LOUDNESS_RELEASE, 2, drc > 0 ? ComputeMsLoudnessReleaseTime() : 6)) ok = true;
            if (PolicySetBool(pc, epId, true, FMTID_MS_LOUDNESS_ENABLE, 2, pushedLoudOn)) ok = true;

            if (useHp)
            {
                PolicySetBool(pc, epId, true, FMTID_MS_HP_VIRTUALIZATION, 2, pushedVirtOn);
                PolicySetBool(pc, epId, true, FMTID_MS_VIRTUAL_SURROUND, 2, false);
            }
            else
            {
                PolicySetBool(pc, epId, true, FMTID_MS_VIRTUAL_SURROUND, 2, pushedVirtOn);
                PolicySetBool(pc, epId, true, FMTID_MS_HP_VIRTUALIZATION, 2, false);
            }
            return ok;
        }

        public int[] ReadLiveRealtekEq10CentiDb(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) deviceId = _activeDeviceId;
            if (string.IsNullOrEmpty(deviceId)) return null;
            IPolicyConfig pc = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"));
                if (t == null) return null;
                pc = (IPolicyConfig)Activator.CreateInstance(t);
                PROPERTYKEY k = new PROPERTYKEY { fmtid = FMTID_REALTEK_APO_FX, pid = 6 };
                PROPVARIANT pv;
                if (pc.GetPropertyValue(deviceId, 1, ref k, out pv) == 0 && pv.vt == VT_BLOB && pv.blobSize >= 40 && pv.blobData != IntPtr.Zero)
                {
                    int[] vals = new int[10];
                    for (int i = 0; i < 10; i++) vals[i] = Marshal.ReadInt32(pv.blobData, i * 4);
                    return vals;
                }
            }
            catch { }
            finally { if (pc != null) Marshal.ReleaseComObject(pc); }
            return null;
        }

        public int ReadLiveMicrosoftBassBoostDb(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) deviceId = _activeDeviceId;
            if (string.IsNullOrEmpty(deviceId)) return -1;
            IPolicyConfig pc = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"));
                if (t == null) return -1;
                pc = (IPolicyConfig)Activator.CreateInstance(t);
                PROPERTYKEY k = new PROPERTYKEY { fmtid = FMTID_MS_BASS_BOOST_LEVEL, pid = 2 };
                PROPVARIANT pv;
                if (pc.GetPropertyValue(deviceId, 1, ref k, out pv) == 0 && (pv.vt == VT_I4 || pv.vt == VT_UI4))
                    return pv.lVal;
            }
            catch { }
            finally { if (pc != null) Marshal.ReleaseComObject(pc); }
            return -1;
        }

        public void ApplyHardwareApoProfile()
        {
            if (_thxDetected) ReadExistingThxApoSequence();

            // 1. THX Spatial Audio live COM path (active Razer laptops with THXOutAPO/VSSrv)
            bool vsSrvLive = _thxDetected && PushLiveToVsSrvCom();

            // 2. Write Windows Spatial Audio encoder state directly to detected speakers/headphones
            int spatialSynced = ApplyWindowsSpatialToDetectedSpeakers();

            // 3. LIVE MULTI-APO FX WRITE (Realtek RtkAPOMFX 10-Band EQ + Loudness + EAX, Microsoft Home Theater Bass/Loudness/Virt)
            int realtekSynced = 0;
            int msHomeSynced = 0;
            double[] lastRtkEq10 = null;
            int lastMsBassDb = 0;
            bool lastMsLoud = false;
            bool lastMsVirt = false;

            IPolicyConfig pc = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"));
                if (t != null) pc = (IPolicyConfig)Activator.CreateInstance(t);
                if (pc != null)
                {
                    List<string> targetEps = new List<string>();
                    if (!string.IsNullOrEmpty(_activeDeviceId)) targetEps.Add(_activeDeviceId);
                    if (!string.IsNullOrEmpty(_linkedSpeakerDeviceId) && !ContainsIgnoreCase(targetEps, _linkedSpeakerDeviceId))
                        targetEps.Add(_linkedSpeakerDeviceId);
                    if (!string.IsNullOrEmpty(_primaryPhysicalSpeakerId) && !ContainsIgnoreCase(targetEps, _primaryPhysicalSpeakerId))
                        targetEps.Add(_primaryPhysicalSpeakerId);
                    // Also include all active physical endpoints so switching speakers/headphones or routing via THXVAD never leaves stale APO FX stuck
                    foreach (AudioOutputDeviceInfo devInfo in GetActiveOutputDevices())
                    {
                        if (!string.IsNullOrEmpty(devInfo.Id) && !ContainsIgnoreCase(targetEps, devInfo.Id))
                            targetEps.Add(devInfo.Id);
                    }

                    // ONLY neutralize downstream Realtek APO if THX Spatial's own Speaker/HP endpoint is genuinely
                    // carrying active audio signal right now! When audio plays directly on Realtek USB/HDA Speakers
                    // or Headphones (even if Windows default is Chat THX or idle Audio THX), ALWAYS push live to Realtek!
                    bool thxActivelyPlaying = false;
                    if (vsSrvLive && !string.IsNullOrEmpty(_primaryThxEndpointId))
                    {
                        IMMDeviceEnumerator pkEn = null;
                        try
                        {
                            Type et = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
                            pkEn = (IMMDeviceEnumerator)Activator.CreateInstance(et);
                            thxActivelyPlaying = GetEndpointPeakValue(pkEn, _primaryThxEndpointId) > 0.0005f;
                        }
                        catch { }
                        finally { if (pkEn != null) Marshal.ReleaseComObject(pkEn); }
                    }
                    bool neutralizeDownstreamRealtek = vsSrvLive && thxActivelyPlaying &&
                        string.Equals(_activeDeviceId, _primaryThxEndpointId, StringComparison.OrdinalIgnoreCase);

                    foreach (string epId in targetEps)
                    {
                        EndpointApoKind kind = DetectEndpointApoKind(epId);
                        string epName = LookupFriendlyNameFromRegistry(epId);
                        bool epIsHp = _headphoneOpt ||
                            epName.IndexOf("Headphone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            epName.IndexOf("Headset", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            epName.IndexOf("Earbud", StringComparison.OrdinalIgnoreCase) >= 0;

                        if (kind == EndpointApoKind.RealtekApo)
                        {
                            if (neutralizeDownstreamRealtek)
                            {
                                // THX Spatial Audio via VSSrv COM is actively processing the stream; bypass downstream Realtek EQ/EAX/Loudness so it never double-EQs or muddies THX output
                                PolicySetUi4(pc, epId, true, FMTID_REALTEK_APO_FX, 5, 0u);
                                PolicySetUi4(pc, epId, true, FMTID_REALTEK_APO_FX, 9, 0u);
                                PolicySetUi4(pc, epId, true, FMTID_REALTEK_APO_FX, 1, 0u);
                                PolicySetBool(pc, epId, true, FMTID_MS_LOUDNESS_ENABLE, 2, false);
                                continue;
                            }
                            if (!_effectsBypass && PolicySetUi4(pc, epId, true, FMTID_ENDPOINT_SYSFX, 5, 0u))
                            {
                                if (string.Equals(epId, _activeDeviceId, StringComparison.OrdinalIgnoreCase))
                                {
                                    _sysFxEnabled = true;
                                    if (_capabilities != null) _capabilities.SysFxEnhancementsEnabled = true;
                                }
                            }
                            double[] eq10;
                            if (PushLiveToRealtekApo(pc, epId, epIsHp, out eq10))
                            {
                                realtekSynced++;
                                if (string.Equals(epId, _activeDeviceId, StringComparison.OrdinalIgnoreCase) || lastRtkEq10 == null)
                                    lastRtkEq10 = eq10;
                            }
                        }
                        else if (kind == EndpointApoKind.MicrosoftHomeTheater)
                        {
                            if (neutralizeDownstreamRealtek)
                            {
                                PolicySetBool(pc, epId, true, FMTID_MS_BASS_BOOST_ENABLE, 2, false);
                                PolicySetBool(pc, epId, true, FMTID_MS_LOUDNESS_ENABLE, 2, false);
                                continue;
                            }
                            if (!_effectsBypass && PolicySetUi4(pc, epId, true, FMTID_ENDPOINT_SYSFX, 5, 0u))
                            {
                                if (string.Equals(epId, _activeDeviceId, StringComparison.OrdinalIgnoreCase))
                                {
                                    _sysFxEnabled = true;
                                    if (_capabilities != null) _capabilities.SysFxEnhancementsEnabled = true;
                                }
                            }
                            int bDb; bool lOn, vOn;
                            if (PushLiveToMicrosoftHomeTheaterApo(pc, epId, epIsHp, out bDb, out lOn, out vOn))
                            {
                                msHomeSynced++;
                                if (string.Equals(epId, _activeDeviceId, StringComparison.OrdinalIgnoreCase) || msHomeSynced == 1)
                                {
                                    lastMsBassDb = bDb; lastMsLoud = lOn; lastMsVirt = vOn;
                                }
                            }
                        }
                        else if (kind == EndpointApoKind.ThxSpatial)
                        {
                            if (!_effectsBypass && PolicySetUi4(pc, epId, true, FMTID_ENDPOINT_SYSFX, 5, 0u))
                            {
                                if (string.Equals(epId, _activeDeviceId, StringComparison.OrdinalIgnoreCase))
                                {
                                    _sysFxEnabled = true;
                                    if (_capabilities != null) _capabilities.SysFxEnhancementsEnabled = true;
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            finally { if (pc != null) Marshal.ReleaseComObject(pc); }

            // 4. DUAL-WRITE THX PropertyStore JSON + Protobuf (strictly on genuinely detected THX APO endpoints)
            int thxSynced = 0;
            int pbBytes = 0;
            bool signaled = false;
            if (_thxDetected && _cachedThxTargets.Count > 0)
            {
                _thxApoSequenceNumber++;
                PROPERTYKEY jsonKey = new PROPERTYKEY { fmtid = FMTID_THX_APO, pid = 6 };
                PROPERTYKEY pbKey = new PROPERTYKEY { fmtid = FMTID_THX_APO, pid = 7 };

                foreach (Tuple<string, bool> ep in _cachedThxTargets)
                {
                    bool useHp = _headphoneOpt || ep.Item2;
                    string json = BuildThxHardwareApoJson(useHp);
                    byte[] pb = BuildThxHardwareApoProtobuf(useHp);
                    pbBytes = pb.Length;

                    IntPtr strPtr = Marshal.StringToCoTaskMemUni(json);
                    IntPtr blobPtr = Marshal.AllocCoTaskMem(pb.Length);
                    try
                    {
                        PROPVARIANT pvJson = new PROPVARIANT { vt = VT_LPWSTR, ptrVal = strPtr };
                        Marshal.Copy(pb, 0, blobPtr, pb.Length);
                        PROPVARIANT pvPb = new PROPVARIANT { vt = VT_BLOB, blobSize = (uint)pb.Length, blobData = blobPtr };
                        bool ok1 = TryPolicyConfigSetProperty(ep.Item1, false, ref jsonKey, ref pvJson);
                        bool ok2 = TryPolicyConfigSetProperty(ep.Item1, false, ref pbKey, ref pvPb);
                        TryPropertyStoreCommit(ep.Item1, ref jsonKey, ref pvJson);
                        TryPropertyStoreCommit(ep.Item1, ref pbKey, ref pvPb);
                        if (ok1 || ok2) thxSynced++;
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(strPtr);
                        Marshal.FreeCoTaskMem(blobPtr);
                    }
                }

                if (!vsSrvLive) signaled = SignalThxApoUpdateEvent();
            }

            if (realtekSynced > 0 && lastRtkEq10 != null)
            {
                string loudTag = (!_effectsBypass && (ComputeHardwareDrcLevel() > 0 || _thxSoundNorm)) ? "Loudness:ON" : "Loudness:OFF";
                string roomTag = (!_effectsBypass && _roomSize != SpatialRoomSize.Studio) ? (" · EAX:" + _roomSize) : "";
                string thxTag = vsSrvLive ? " + THX VSSrv" : "";
                _lastHardwareApoSyncStatus = string.Format("LIVE REALTEK APO SYNC ({0} | 10-Band EQ [{1:+0.0;-0.0;0.0}/{2:+0.0;-0.0;0.0}/{3:+0.0;-0.0;0.0}dB] · {4}{5} | EP:{6}{7})",
                    GetActiveSpatialSummary(), lastRtkEq10[1], lastRtkEq10[5], lastRtkEq10[8], loudTag, roomTag, realtekSynced, thxTag);
            }
            else if (vsSrvLive)
            {
                _lastHardwareApoSyncStatus = string.Format("LIVE VSSrv COM HARDWARE SYNC ({0} | THXOutAPO:LIVE | EQ31+DRC+Spatial PUSHED | SpatialEP:{1})",
                    GetActiveSpatialSummary(), spatialSynced);
            }
            else if (_activeApoKind == EndpointApoKind.MicrosoftHomeTheater && msHomeSynced > 0)
            {
                _lastHardwareApoSyncStatus = string.Format("LIVE MS HOME THEATER APO SYNC ({0} | BassBoost:+{1}dB@60Hz · Loudness:{2} · Virt:{3} | EP:{4})",
                    GetActiveSpatialSummary(), lastMsBassDb, lastMsLoud ? "ON" : "OFF", lastMsVirt ? "ON" : "OFF", msHomeSynced);
            }
            else if (thxSynced > 0 || realtekSynced > 0 || msHomeSynced > 0 || spatialSynced > 0)
            {
                _lastHardwareApoSyncStatus = string.Format("LIVE HARDWARE SYNC ({0} | RTK:{1} MSFX:{2} THX:{3} {4} | Spatial:{5} EP)",
                    GetActiveSpatialSummary(), realtekSynced, msHomeSynced, thxSynced,
                    signaled ? "APO-SIGNALED" : "PropStore", spatialSynced);
            }
            else
            {
                _lastHardwareApoSyncStatus = string.Format("Windows Audio Core Ready ({0})", GetActiveSpatialSummary());
            }
        }

        private static bool TryPropertyStoreCommit(string deviceId, ref PROPERTYKEY key, ref PROPVARIANT pv)
        {
            if (string.IsNullOrEmpty(deviceId)) return false;
            IMMDeviceEnumerator en = null;
            IMMDevice dev = null;
            IPropertyStore store = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
                en = (IMMDeviceEnumerator)Activator.CreateInstance(t);
                if (en.GetDevice(deviceId, out dev) != 0 || dev == null) return false;
                if (dev.OpenPropertyStore(STGM_READWRITE, out store) != 0 || store == null) return false;
                if (store.SetValue(ref key, ref pv) != 0) return false;
                return store.Commit() == 0;
            }
            catch { return false; }
            finally
            {
                if (store != null) Marshal.ReleaseComObject(store);
                if (dev != null) Marshal.ReleaseComObject(dev);
                if (en != null) Marshal.ReleaseComObject(en);
            }
        }

        private static void PbWriteTag(Stream s, int fieldNum, int wireType) { PbWriteRawVarint(s, (uint)((fieldNum << 3) | wireType)); }
        private static void PbWriteRawVarint(Stream s, uint val)
        {
            while (val >= 0x80) { s.WriteByte((byte)((val & 0x7F) | 0x80)); val >>= 7; }
            s.WriteByte((byte)val);
        }
        private static void PbWriteVarintField(Stream s, int fieldNum, uint val) { PbWriteTag(s, fieldNum, 0); PbWriteRawVarint(s, val); }
        private static void PbWriteDoubleField(Stream s, int fieldNum, double val) { PbWriteTag(s, fieldNum, 1); byte[] b = BitConverter.GetBytes(val); s.Write(b, 0, b.Length); }
        private static void PbWriteFloatField(Stream s, int fieldNum, float val) { PbWriteTag(s, fieldNum, 5); byte[] b = BitConverter.GetBytes(val); s.Write(b, 0, b.Length); }
        private static void PbWriteStringField(Stream s, int fieldNum, string val)
        {
            byte[] b = Encoding.UTF8.GetBytes(val ?? "");
            PbWriteBytesField(s, fieldNum, b);
        }
        private static void PbWriteBytesField(Stream s, int fieldNum, byte[] data)
        {
            PbWriteTag(s, fieldNum, 2);
            PbWriteRawVarint(s, (uint)data.Length);
            s.Write(data, 0, data.Length);
        }
        private static void PbWritePackedDoublesField(Stream s, int fieldNum, double[] vals)
        {
            PbWriteTag(s, fieldNum, 2);
            PbWriteRawVarint(s, (uint)(vals.Length * 8));
            foreach (double d in vals) { byte[] b = BitConverter.GetBytes(d); s.Write(b, 0, 8); }
        }

        private static bool TryPolicyConfigSetProperty(string deviceId, bool fxStore, ref PROPERTYKEY key, ref PROPVARIANT pv)
        {
            if (string.IsNullOrEmpty(deviceId)) return false;
            IPolicyConfig pc = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"));
                if (t == null) return false;
                pc = (IPolicyConfig)Activator.CreateInstance(t);
                return pc.SetPropertyValue(deviceId, fxStore ? 1 : 0, ref key, ref pv) == 0;
            }
            catch { return false; }
            finally { if (pc != null) Marshal.ReleaseComObject(pc); }
        }

        private static string CollectEndpointApoClsids(RegistryKey fk)
        {
            if (fk == null) return "";
            StringBuilder sb = new StringBuilder();
            string[] keys = new string[]
            {
                "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},1",
                "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},2",
                "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5",
                "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},6",
                "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},7",
                "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},13",
                "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},14",
                "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},15"
            };
            foreach (string k in keys)
            {
                object v = fk.GetValue(k);
                if (v is string) sb.Append((string)v).Append(';');
                else if (v is string[])
                {
                    foreach (string s in (string[])v) sb.Append(s).Append(';');
                }
            }
            return sb.ToString();
        }

        public static EndpointApoKind DetectEndpointApoKind(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return EndpointApoKind.GenericWindows;
            string guid = StripEndpointPrefix(deviceId);
            try
            {
                string friendly = LookupFriendlyNameFromRegistry(deviceId);
                using (RegistryKey fk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guid + @"\FxProperties"))
                {
                    if (fk == null) return EndpointApoKind.GenericWindows;
                    string apoName = (fk.GetValue("{b725f130-47ef-101a-a5f1-02608c9eebac},10") as string) ?? "";
                    string clsids = CollectEndpointApoClsids(fk);

                    if (apoName.IndexOf("THX", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        apoName.IndexOf("Chat APO", StringComparison.OrdinalIgnoreCase) < 0)
                        return EndpointApoKind.ThxSpatial;

                    if (friendly.IndexOf("THX Spatial", StringComparison.OrdinalIgnoreCase) >= 0)
                        return EndpointApoKind.ThxSpatial;

                    // Realtek Composite SFX/MFX/EFX CLSIDs (RtkMicUUn64.dll / RtkAPO64.dll) or Realtek FxProperties signature
                    if (clsids.IndexOf("DDD6EC70-B6A2-460b-BEB2-BB8138FE9CE9", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        clsids.IndexOf("ACE4B6FC-0E07-4f56-A9FF-1526DD35AB3B", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        clsids.IndexOf("AB8EDD89-64A1-4d58-A961-34E85144060F", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        clsids.IndexOf("711420AA-C91F-42C2-A6C2-5A5AEC1EC524", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        clsids.IndexOf("7124F7CB-C311-4ADD-8D7C-BD6973BE261D", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        fk.GetValue("{83F774AE-6AD4-4737-98CC-6092E12453CC},2") != null ||
                        fk.GetValue("{3BA0CD54-830F-4551-A6EB-F3EAB68E3700},3") != null ||
                        apoName.IndexOf("Realtek", StringComparison.OrdinalIgnoreCase) >= 0)
                        return EndpointApoKind.RealtekApo;

                    // Microsoft Audio Home Theater Effects (WMALFXGFXDSP.dll)
                    if (apoName.IndexOf("Home Theater", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        clsids.IndexOf("13AB3EBD-137E-4903-9D89-60BE8277FD17", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        clsids.IndexOf("C9453E73-8C5C-4463-9984-AF8BAB2F5447", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        clsids.IndexOf("62dc1a93-ae24-464c-a43e-452f824c4250", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        clsids.IndexOf("637c490d-eee3-4c0a-973f-371958802da2", StringComparison.OrdinalIgnoreCase) >= 0)
                        return EndpointApoKind.MicrosoftHomeTheater;

                    // Fallback: inspect CLSID InprocServer32 DLL name for THX / Realtek APOs on other Razer Blade models
                    if (!string.IsNullOrEmpty(clsids))
                    {
                        foreach (string raw in clsids.Split(';'))
                        {
                            string cid = raw.Trim();
                            if (cid.Length < 30) continue;
                            try
                            {
                                using (RegistryKey ck = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\CLSID\" + cid + @"\InprocServer32"))
                                {
                                    string dll = ck != null ? (ck.GetValue("") as string ?? "") : "";
                                    if (dll.IndexOf("THX", StringComparison.OrdinalIgnoreCase) >= 0) return EndpointApoKind.ThxSpatial;
                                    if (dll.IndexOf("Rtk", StringComparison.OrdinalIgnoreCase) >= 0 || dll.IndexOf("Realtek", StringComparison.OrdinalIgnoreCase) >= 0)
                                        return EndpointApoKind.RealtekApo;
                                    if (dll.IndexOf("WMALFXGFXDSP", StringComparison.OrdinalIgnoreCase) >= 0)
                                        return EndpointApoKind.MicrosoftHomeTheater;
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
            return EndpointApoKind.GenericWindows;
        }

        private List<Tuple<string, bool>> ScanActiveThxEndpointTargets()
        {
            List<Tuple<string, bool>> list = new List<Tuple<string, bool>>();
            try
            {
                using (RegistryKey render = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render"))
                {
                    if (render == null) return list;
                    foreach (string sub in render.GetSubKeyNames())
                    {
                        using (RegistryKey dk = render.OpenSubKey(sub))
                        {
                            if (dk == null) continue;
                            object st = dk.GetValue("DeviceState");
                            if (st == null || Convert.ToInt32(st) != 1) continue;
                            string fullId = "{0.0.0.00000000}." + sub;
                            if (DetectEndpointApoKind(fullId) == EndpointApoKind.ThxSpatial)
                            {
                                string name = LookupFriendlyNameFromRegistry(fullId);
                                bool hp = name.IndexOf("Headphone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                          name.IndexOf("Headset", StringComparison.OrdinalIgnoreCase) >= 0;
                                list.Add(Tuple.Create(fullId, hp));
                            }
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        public static string FormatSurroundLabel(SurroundEngineMode mode)
        {
            switch (mode)
            {
                case SurroundEngineMode.DolbyAtmosSpeakers: return "Dolby Atmos (Speakers)";
                case SurroundEngineMode.DolbyAtmosHeadphones: return "Dolby Atmos (Headphones)";
                case SurroundEngineMode.ThxSpatial: return "THX Spatial Audio";
                case SurroundEngineMode.DtsSpatial: return "DTS:X Spatial";
                case SurroundEngineMode.WindowsSonic: return "Windows Sonic";
                default: return "Stereo Direct (Raw)";
            }
        }

        private static string StripEndpointPrefix(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return "";
            return deviceId.Replace("{0.0.0.00000000}.", "");
        }

        private static string ExtractUtf16NullTerminated(byte[] data, int offset, int maxLen)
        {
            if (data == null || offset >= data.Length) return "";
            int len = Math.Min(maxLen, data.Length - offset);
            string raw = Encoding.Unicode.GetString(data, offset, len);
            int nul = raw.IndexOf('\0');
            return nul >= 0 ? raw.Substring(0, nul).Trim() : raw.Trim();
        }

        private static void ReadEndpointHardwareInfo(string deviceId, out int channels, out int sampleRate, out int bits, out string apoName, out bool sysFxEnabled)
        {
            channels = 2; sampleRate = 48000; bits = 24;
            apoName = "Windows Native Audio Pipeline";
            sysFxEnabled = true;
            if (string.IsNullOrEmpty(deviceId)) return;
            string guid = StripEndpointPrefix(deviceId);
            try
            {
                using (RegistryKey fk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guid + @"\FxProperties"))
                {
                    if (fk != null)
                    {
                        string apo = fk.GetValue("{b725f130-47ef-101a-a5f1-02608c9eebac},10") as string;
                        if (!string.IsNullOrWhiteSpace(apo)) apoName = apo.Trim();
                        object dis = fk.GetValue("{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5");
                        if (dis != null) sysFxEnabled = Convert.ToInt32(dis) == 0;
                    }
                }
                if (apoName == "Windows Native Audio Pipeline")
                {
                    EndpointApoKind k = DetectEndpointApoKind(deviceId);
                    if (k == EndpointApoKind.RealtekApo) apoName = "Realtek Hardware Audio APO (RtkAPOMFX 10-Band EQ + Loudness)";
                    else if (k == EndpointApoKind.MicrosoftHomeTheater) apoName = "Microsoft Audio Home Theater Effects (Bass Boost + Loudness)";
                    else if (k == EndpointApoKind.ThxSpatial) apoName = "THX Spatial Audio APO (31-Band EQ + 3D Spatial)";
                }
                using (RegistryKey pk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guid + @"\Properties"))
                {
                    if (pk != null)
                    {
                        byte[] fmt = pk.GetValue("{f19f064d-082c-4e27-bc73-6882a1bb8e4c},0") as byte[];
                        if (fmt != null && fmt.Length >= 24)
                        {
                            int off = 8;
                            int c = BitConverter.ToUInt16(fmt, off + 2);
                            int sr = BitConverter.ToInt32(fmt, off + 4);
                            int bps = BitConverter.ToUInt16(fmt, off + 14);
                            if (c > 0 && c <= 8) channels = c;
                            if (sr >= 44100 && sr <= 384000) sampleRate = sr;
                            if (bps >= 16 && bps <= 32) bits = bps;
                        }
                    }
                }
            }
            catch { }
        }

        private static string LookupFriendlyNameFromRegistry(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return "";
            string guid = StripEndpointPrefix(deviceId);
            try
            {
                using (RegistryKey pk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guid + @"\Properties"))
                {
                    if (pk == null) return "";
                    string devDesc = (pk.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string) ?? "";
                    string iface = (pk.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string) ?? "";
                    if (!string.IsNullOrWhiteSpace(devDesc) && !string.IsNullOrWhiteSpace(iface))
                        return string.Format("{0} ({1})", devDesc.Trim(), iface.Trim());
                    return !string.IsNullOrWhiteSpace(devDesc) ? devDesc.Trim() : iface.Trim();
                }
            }
            catch { return ""; }
        }

        private static bool RegistryKeyExists(RegistryKey root, string subPath)
        {
            try
            {
                using (RegistryKey k = root.OpenSubKey(subPath, false)) return k != null;
            }
            catch { return false; }
        }

        public void Dispose()
        {
            lock (_vsSrvLock) { ReleaseVsSrvComLocked(); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenEvent(uint dwDesiredAccess, bool bInheritHandle, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetEvent(IntPtr hEvent);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);
    }
}
