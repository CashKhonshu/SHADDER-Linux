using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("SHADDER v10 Launcher")]
[assembly: AssemblyDescription("SHADDER v10 — GTA VI PC Runtime & Optimizer")]
[assembly: AssemblyCompany("SHADDER Community")]
[assembly: AssemblyProduct("SHADDER v10")]
[assembly: AssemblyCopyright("SHADDER v10 Build")]
[assembly: AssemblyVersion("10.0.1.0")]
[assembly: AssemblyFileVersion("10.0.1.0")]

namespace ShadderV10
{
    public sealed class HardwareInfo
    {
        public string GpuFullName = "Dedicated GPU";
        public string GpuShortName = "GPU Detected";
        public int VramGb = 0;
        public string VramLabel = "Auto VRAM";
        public bool IsNvidia = false;
        public string CpuShortName = "Multi-Core CPU";
        public int LogicalThreads = Environment.ProcessorCount;
        public int RamGb = 16;
        public int AvailRamGb = 8;
        public string OsName = "Windows 11";
        public string AgilityVersion = "1.620.2";
        public int ScreenWidth = 1920;
        public int ScreenHeight = 1200;

        public static readonly HardwareInfo Current = Detect();

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        private static HardwareInfo Detect()
        {
            var hw = new HardwareInfo();
            try
            {
                const string dispKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
                using (var root = Registry.LocalMachine.OpenSubKey(dispKey))
                {
                    if (root != null)
                    {
                        string bestName = null;
                        ulong bestBytes = 0;
                        foreach (string sub in root.GetSubKeyNames())
                        {
                            if (sub.Length != 4) continue;
                            try
                            {
                                using (var sk = root.OpenSubKey(sub))
                                {
                                    if (sk == null) continue;
                                    string desc = sk.GetValue("DriverDesc") as string;
                                    if (string.IsNullOrWhiteSpace(desc)) continue;
                                    if (desc.IndexOf("Microsoft Basic", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                    ulong mem = 0;
                                    object qw = sk.GetValue("HardwareInformation.qwMemorySize");
                                    if (qw is long) mem = (ulong)(long)qw;
                                    else if (qw is ulong) mem = (ulong)qw;
                                    else if (qw is byte[] && ((byte[])qw).Length >= 8) mem = BitConverter.ToUInt64((byte[])qw, 0);
                                    else
                                    {
                                        object ms = sk.GetValue("HardwareInformation.MemorySize");
                                        if (ms is int) mem = (uint)(int)ms;
                                        else if (ms is byte[] && ((byte[])ms).Length >= 4) mem = BitConverter.ToUInt32((byte[])ms, 0);
                                    }
                                    bool discrete = IsDiscreteName(desc);
                                    ulong score = mem + (discrete ? (1UL << 40) : 0UL);
                                    ulong bestScore = bestBytes + (bestName != null && IsDiscreteName(bestName) ? (1UL << 40) : 0UL);
                                    if (bestName == null || score > bestScore)
                                    {
                                        bestName = desc.Trim();
                                        bestBytes = mem;
                                    }
                                }
                            }
                            catch { }
                        }
                        if (!string.IsNullOrWhiteSpace(bestName))
                        {
                            hw.GpuFullName = bestName;
                            hw.GpuShortName = ShortenGpu(bestName);
                            hw.IsNvidia = bestName.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0
                                || bestName.IndexOf("RTX", StringComparison.OrdinalIgnoreCase) >= 0
                                || bestName.IndexOf("GTX", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (bestBytes > 0)
                            {
                                hw.VramGb = (int)Math.Max(1, Math.Round(bestBytes / (1024.0 * 1024.0 * 1024.0)));
                                hw.VramLabel = hw.VramGb + " GB VRAM";
                            }
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (var ck = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    string cpu = ck != null ? ck.GetValue("ProcessorNameString") as string : null;
                    if (!string.IsNullOrWhiteSpace(cpu))
                        hw.CpuShortName = ShortenCpu(cpu);
                }
                hw.LogicalThreads = Math.Max(2, Environment.ProcessorCount);
            }
            catch { }

            hw.RefreshMemory();

            try
            {
                using (var ok = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (ok != null)
                    {
                        string buildStr = ok.GetValue("CurrentBuildNumber") as string;
                        int build;
                        hw.OsName = (int.TryParse(buildStr, out build) && build >= 22000) ? "Windows 11" : "Windows 10";
                    }
                }
            }
            catch { }

            try
            {
                string d3d = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "engine", "D3D12", "D3D12Core.dll");
                if (File.Exists(d3d))
                {
                    var fvi = FileVersionInfo.GetVersionInfo(d3d);
                    if (!string.IsNullOrWhiteSpace(fvi.ProductVersion))
                    {
                        var parts = fvi.ProductVersion.Split('.');
                        if (parts.Length >= 3) hw.AgilityVersion = parts[0] + "." + parts[1] + "." + parts[2];
                    }
                }
            }
            catch { }

            try
            {
                var scr = System.Windows.Forms.Screen.PrimaryScreen;
                if (scr != null)
                {
                    hw.ScreenWidth = scr.Bounds.Width;
                    hw.ScreenHeight = scr.Bounds.Height;
                }
            }
            catch { }

            return hw;
        }

        public void RefreshMemory()
        {
            try
            {
                var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref ms) && ms.ullTotalPhys > 0)
                {
                    RamGb = (int)Math.Max(4, Math.Round(ms.ullTotalPhys / (1024.0 * 1024.0 * 1024.0)));
                    AvailRamGb = (int)Math.Round(ms.ullAvailPhys / (1024.0 * 1024.0 * 1024.0));
                }
            }
            catch { }
        }

        private static bool IsDiscreteName(string desc)
        {
            return desc.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0
                || desc.IndexOf("RTX", StringComparison.OrdinalIgnoreCase) >= 0
                || desc.IndexOf("GTX", StringComparison.OrdinalIgnoreCase) >= 0
                || desc.IndexOf("Radeon RX", StringComparison.OrdinalIgnoreCase) >= 0
                || desc.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string ShortenGpu(string name)
        {
            string s = name.Replace("NVIDIA GeForce ", "").Replace("AMD Radeon(TM) ", "Radeon ").Replace("AMD ", "").Replace(" GPU", "").Trim();
            return s.Length > 24 ? s.Substring(0, 24).Trim() : s;
        }

        private static string ShortenCpu(string name)
        {
            string s = Regex.Replace(name, @"\(R\)|\(TM\)|CPU|Processor|with Radeon.*|@.*", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s+", " ").Trim();
            s = s.Replace("AMD ", "").Replace("Intel Core ", "Core ").Trim();
            return s.Length > 24 ? s.Substring(0, 24).Trim() : s;
        }
    }

    public sealed class ShadderConfig
    {
        public string GameExe = "";
        public string DataDir = "";
        public string CacheDir = "";
        public string LogDir = "";
        public int SelectedArtwork = 0;

        public string Preset = "6gb_1610_smooth";
        public string ConsoleProfile = "series-s";
        public string DisplayMode = "borderless";
        public string Resolution = "1920x1200";
        public bool UltrawidePatches = true;
        public string Hdr = "off";
        public string FrameRate = "60";
        public bool NoTearing = true;
        public bool VSync = false;

        public string Upscaler = "dlss";
        public string UpscalerMode = "quality";
        public string DlssPreset = "auto";
        public string DlssInt8 = "auto-int8";
        public string Sharpening = "0.3";
        public string Sharpener = "rcas";
        public string RayReconstruction = "off";
        public string FrameGenerator = "dlss";
        public string FrameGeneration = "2x";
        public string FgFpsCap = "off";
        public string Reflex = "boost";
        public string FrameWarp = "off";

        public string FirstPerson = "off";
        public string FirstPersonFov = "game";
        public bool PerfOverlayOnStart = false;
        public string PanelScale = "100%";
        public bool HidePipelineBanner = false;

        public string StreamBudgetMb = "1850";
        public string CardBudgetMb = "4800";
        public string TextureDetail = "1 level down";
        public string KeptMipsMb = "128";
        public string ArenaKeepMb = "256";
        public string MipBias = "auto";
        public string Anisotropy = "8";
        public string DStorageCacheGb = "default";
        public string RtMinimizeMemory = "on";
        public string RtPositionsMb = "256";
        public string RtFastTrace = "off";

        public string VisualProfile = "balanced_console";
        public string DrawScale = "100%";
        public string CrowdDensity = "85%";
        public string TrafficDensity = "85%";
        public bool FmaSplit = true;
        public bool HairTileShadows = true;
        public bool WeatherFix = true;
        public string MotionBlur = "off";
        public string DepthOfField = "on";
        public string Vignette = "on";
        public string AimVignette = "on";
        public string DarkEdges = "on";
        public string HeatHaze = "on";
        public string GameLanguage = "auto";

        public bool UltimateEdition = true;
        public bool ViceCityPack = true;
        public bool EnableWorldSmith = true;
        public string SubrenderWorkers = "auto";
        public bool SkipIntro = true;
        public bool AsyncCompute = true;
        public bool LazyPipelines = false;
        public bool ParachuteGuard = true;
        public bool AutoMinimize = true;
        public bool AboveNormalPriority = true;
        public bool GpuCrashDiagnostics = false;
        public bool NvHeapPrompted = false;
        public string DsInput = "auto";
        public bool DsTriggers = true;
        public string DsTriggerStrength = "strong";
        public bool DsHaptics = true;
        public string ExtraSwitches = "";

        public ShadderConfig()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            DataDir = System.IO.Path.Combine(baseDir, "data");
            CacheDir = System.IO.Path.Combine(baseDir, "cache");
            LogDir = System.IO.Path.Combine(baseDir, "logs");

            string[] candidates = new[]
            {
                @"E:\GTA6.Xbox.v1.0.2.1\game_scarlett_master.exe",
                @"D:\GTA6.Xbox.v1.0.2.1\game_scarlett_master.exe",
                @"C:\GTA6.Xbox.v1.0.2.1\game_scarlett_master.exe",
                System.IO.Path.Combine(baseDir, "game_scarlett_master.exe")
            };
            foreach (var c in candidates)
            {
                if (File.Exists(c)) { GameExe = c; break; }
            }

            var hw = HardwareInfo.Current;
            bool is1610 = hw.ScreenWidth > 0 && hw.ScreenHeight > 0 && Math.Abs((double)hw.ScreenWidth / hw.ScreenHeight - 1.6) < 0.05;
            if (hw.VramGb > 0 && hw.VramGb <= 6)
                ApplyPreset("6gb_1610_smooth", is1610);
            else if (hw.VramGb > 6 && hw.VramGb <= 12)
                ApplyPreset("8gb_high", is1610);
            else if (hw.VramGb > 12)
                ApplyPreset("16gb_ultra", is1610);
            else
                ApplyPreset("6gb_1610_smooth", is1610);
        }

        public void ApplyPreset(string id, bool prefer1610)
        {
            var hw = HardwareInfo.Current;
            Preset = id;
            if (id == "6gb_1610_smooth")
            {
                ConsoleProfile = "series-s";
                Resolution = prefer1610 ? "1920x1200" : "1920x1080";
                UltrawidePatches = prefer1610;
                DisplayMode = "borderless";
                Upscaler = hw.IsNvidia ? "dlss" : "xess";
                UpscalerMode = "quality"; // 1280x800 internal (>=720p base)
                DlssPreset = "auto";      // CNN Preset E on RTX 20/30
                DlssInt8 = "auto-int8";
                FrameGenerator = hw.IsNvidia ? "dlss" : "xess";
                FrameGeneration = "2x";
                FgFpsCap = "off";
                FrameRate = "60";
                Reflex = hw.IsNvidia ? "boost" : "off";
                Sharpening = "0.3";
                Sharpener = "rcas";
                StreamBudgetMb = "1850";
                CardBudgetMb = "4800";
                TextureDetail = "1 level down"; // Stops 6.1 GB overflow & emergency level-2 blur!
                KeptMipsMb = "128";
                ArenaKeepMb = "256";
                Anisotropy = "8";
                MipBias = "auto";
                RtMinimizeMemory = "on";
                RtPositionsMb = "256";
                RtFastTrace = "off";
                VisualProfile = "balanced_console";
                DrawScale = "100%";
                CrowdDensity = "85%";
                TrafficDensity = "85%";
                NoTearing = true;
                VSync = false;
                FmaSplit = true;
                HairTileShadows = true;
                WeatherFix = true;
            }
            else if (id == "6gb_max_fps")
            {
                ConsoleProfile = "series-s";
                Resolution = prefer1610 ? "1680x1050" : "1920x1080";
                UltrawidePatches = prefer1610;
                DisplayMode = "borderless";
                Upscaler = hw.IsNvidia ? "dlss" : "xess";
                UpscalerMode = prefer1610 ? "quality" : "balanced"; // ~1120x700 internal
                DlssPreset = "auto";
                DlssInt8 = "auto-perf";
                FrameGenerator = hw.IsNvidia ? "dlss" : "xess";
                FrameGeneration = "2x";
                FgFpsCap = "off";
                FrameRate = "60";
                Reflex = hw.IsNvidia ? "boost" : "off";
                Sharpening = "0.3";
                Sharpener = "rcas";
                StreamBudgetMb = "1800";
                CardBudgetMb = "4700";
                TextureDetail = "1 level down";
                KeptMipsMb = "128";
                ArenaKeepMb = "256";
                Anisotropy = "8";
                MipBias = "auto";
                RtMinimizeMemory = "on";
                RtPositionsMb = "192";
                RtFastTrace = "off";
                VisualProfile = "max_fps";
                DrawScale = "80%";
                CrowdDensity = "75%";
                TrafficDensity = "75%";
                NoTearing = true;
                VSync = false;
                FmaSplit = true;
                HairTileShadows = true;
                WeatherFix = true;
            }
            else if (id == "8gb_high")
            {
                ConsoleProfile = "series-x";
                Resolution = prefer1610 ? "1920x1200" : "1920x1080";
                UltrawidePatches = prefer1610;
                DisplayMode = "borderless";
                Upscaler = hw.IsNvidia ? "dlss" : "xess";
                UpscalerMode = "quality";
                DlssPreset = "auto";
                DlssInt8 = "auto-int8";
                FrameGenerator = hw.IsNvidia ? "dlss" : "xess";
                FrameGeneration = "2x";
                FgFpsCap = "off";
                FrameRate = "60";
                Reflex = hw.IsNvidia ? "boost" : "off";
                Sharpening = "0.3";
                Sharpener = "rcas";
                StreamBudgetMb = "3200";
                CardBudgetMb = "default";
                TextureDetail = "full";
                KeptMipsMb = "256";
                ArenaKeepMb = "256";
                Anisotropy = "16";
                MipBias = "auto";
                RtMinimizeMemory = "auto";
                RtPositionsMb = "384";
                RtFastTrace = "auto";
                VisualProfile = "balanced_console";
                DrawScale = "100%";
                CrowdDensity = "100%";
                TrafficDensity = "100%";
                NoTearing = true;
                VSync = false;
                FmaSplit = true;
                HairTileShadows = true;
                WeatherFix = true;
            }
            else if (id == "16gb_ultra")
            {
                ConsoleProfile = "series-x";
                Resolution = prefer1610 ? "2560x1600" : "2560x1440";
                UltrawidePatches = prefer1610;
                DisplayMode = "borderless";
                Upscaler = hw.IsNvidia ? "dlss" : "xess";
                UpscalerMode = "quality";
                DlssPreset = "K";
                DlssInt8 = "off";
                FrameGenerator = hw.IsNvidia ? "dlss" : "xess";
                FrameGeneration = "2x";
                FgFpsCap = "off";
                FrameRate = "60";
                Reflex = hw.IsNvidia ? "boost" : "off";
                Sharpening = "0.2";
                Sharpener = "rcas";
                StreamBudgetMb = "default";
                CardBudgetMb = "default";
                TextureDetail = "full";
                KeptMipsMb = "default";
                ArenaKeepMb = "256";
                Anisotropy = "16";
                MipBias = "auto";
                RtMinimizeMemory = "off";
                RtPositionsMb = "512";
                RtFastTrace = "all";
                VisualProfile = "stock";
                DrawScale = "100%";
                CrowdDensity = "100%";
                TrafficDensity = "100%";
                NoTearing = true;
                VSync = false;
                FmaSplit = true;
                HairTileShadows = true;
                WeatherFix = true;
            }
        }

        public void Load(string path)
        {
            if (!File.Exists(path)) return;
            foreach (var raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "GameExe": if (!string.IsNullOrWhiteSpace(v)) GameExe = v; break;
                    case "DataDir": if (!string.IsNullOrWhiteSpace(v)) DataDir = v; break;
                    case "CacheDir": if (!string.IsNullOrWhiteSpace(v)) CacheDir = v; break;
                    case "LogDir": if (!string.IsNullOrWhiteSpace(v)) LogDir = v; break;
                    case "SelectedArtwork": int a; if (int.TryParse(v, out a)) SelectedArtwork = a; break;
                    case "Preset": Preset = v; break;
                    case "ConsoleProfile": ConsoleProfile = v; break;
                    case "DisplayMode": DisplayMode = v; break;
                    case "Resolution": Resolution = v; break;
                    case "UltrawidePatches": UltrawidePatches = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "Hdr": Hdr = v; break;
                    case "FrameRate": FrameRate = v; break;
                    case "NoTearing": NoTearing = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "VSync": VSync = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "Upscaler": Upscaler = v; break;
                    case "UpscalerMode": UpscalerMode = v; break;
                    case "DlssPreset": DlssPreset = v; break;
                    case "DlssInt8": DlssInt8 = v; break;
                    case "Sharpening": Sharpening = v; break;
                    case "Sharpener": Sharpener = v; break;
                    case "RayReconstruction": RayReconstruction = v; break;
                    case "FrameGenerator": FrameGenerator = v; break;
                    case "FrameGeneration": FrameGeneration = v; break;
                    case "FgFpsCap": FgFpsCap = v; break;
                    case "Reflex": Reflex = v; break;
                    case "FrameWarp": FrameWarp = v; break;
                    case "FirstPerson": FirstPerson = v; break;
                    case "FirstPersonFov": FirstPersonFov = v; break;
                    case "PerfOverlayOnStart": PerfOverlayOnStart = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "PanelScale": PanelScale = v; break;
                    case "HidePipelineBanner": HidePipelineBanner = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "StreamBudgetMb": StreamBudgetMb = v; break;
                    case "CardBudgetMb": CardBudgetMb = v; break;
                    case "TextureDetail": TextureDetail = v; break;
                    case "KeptMipsMb": KeptMipsMb = v; break;
                    case "ArenaKeepMb": ArenaKeepMb = v; break;
                    case "MipBias": MipBias = v; break;
                    case "Anisotropy": Anisotropy = v; break;
                    case "DStorageCacheGb": DStorageCacheGb = v; break;
                    case "RtMinimizeMemory": RtMinimizeMemory = v; break;
                    case "RtPositionsMb": RtPositionsMb = v; break;
                    case "RtFastTrace": RtFastTrace = v; break;
                    case "VisualProfile": VisualProfile = v; break;
                    case "DrawScale": DrawScale = v; break;
                    case "CrowdDensity": CrowdDensity = v == "90%" ? "85%" : v; break;
                    case "TrafficDensity": TrafficDensity = v == "90%" ? "85%" : v; break;
                    case "FmaSplit": FmaSplit = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "HairTileShadows": HairTileShadows = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "WeatherFix": WeatherFix = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "MotionBlur": MotionBlur = v; break;
                    case "DepthOfField": DepthOfField = v; break;
                    case "Vignette": Vignette = v; break;
                    case "AimVignette": AimVignette = v; break;
                    case "DarkEdges": DarkEdges = v; break;
                    case "HeatHaze": HeatHaze = v; break;
                    case "GameLanguage": GameLanguage = v; break;
                    case "UltimateEdition": UltimateEdition = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "ViceCityPack": ViceCityPack = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "EnableWorldSmith": EnableWorldSmith = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "SubrenderWorkers": SubrenderWorkers = v; break;
                    case "SkipIntro": SkipIntro = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "AsyncCompute": AsyncCompute = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "LazyPipelines": LazyPipelines = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "ParachuteGuard": ParachuteGuard = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "AutoMinimize": AutoMinimize = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "AboveNormalPriority": AboveNormalPriority = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "GpuCrashDiagnostics": GpuCrashDiagnostics = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "NvHeapPrompted": NvHeapPrompted = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "DsInput": DsInput = v; break;
                    case "DsTriggers": DsTriggers = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "DsTriggerStrength": DsTriggerStrength = v; break;
                    case "DsHaptics": DsHaptics = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "ExtraSwitches": ExtraSwitches = v; break;
                }
            }
        }

        public void Save(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# SHADDER v10 Configuration");
            Action<string, string> w = (k, v) => sb.Append(k).Append('=').AppendLine(v ?? "");
            Action<string, bool> wb = (k, v) => sb.Append(k).Append('=').AppendLine(v ? "1" : "0");
            w("GameExe", GameExe);
            w("DataDir", DataDir);
            w("CacheDir", CacheDir);
            w("LogDir", LogDir);
            w("SelectedArtwork", SelectedArtwork.ToString(CultureInfo.InvariantCulture));
            w("Preset", Preset);
            w("ConsoleProfile", ConsoleProfile);
            w("DisplayMode", DisplayMode);
            w("Resolution", Resolution);
            wb("UltrawidePatches", UltrawidePatches);
            w("Hdr", Hdr);
            w("FrameRate", FrameRate);
            wb("NoTearing", NoTearing);
            wb("VSync", VSync);
            w("Upscaler", Upscaler);
            w("UpscalerMode", UpscalerMode);
            w("DlssPreset", DlssPreset);
            w("DlssInt8", DlssInt8);
            w("Sharpening", Sharpening);
            w("Sharpener", Sharpener);
            w("RayReconstruction", RayReconstruction);
            w("FrameGenerator", FrameGenerator);
            w("FrameGeneration", FrameGeneration);
            w("FgFpsCap", FgFpsCap);
            w("Reflex", Reflex);
            w("FrameWarp", FrameWarp);
            w("FirstPerson", FirstPerson);
            w("FirstPersonFov", FirstPersonFov);
            wb("PerfOverlayOnStart", PerfOverlayOnStart);
            w("PanelScale", PanelScale);
            wb("HidePipelineBanner", HidePipelineBanner);
            w("StreamBudgetMb", StreamBudgetMb);
            w("CardBudgetMb", CardBudgetMb);
            w("TextureDetail", TextureDetail);
            w("KeptMipsMb", KeptMipsMb);
            w("ArenaKeepMb", ArenaKeepMb);
            w("MipBias", MipBias);
            w("Anisotropy", Anisotropy);
            w("DStorageCacheGb", DStorageCacheGb);
            w("RtMinimizeMemory", RtMinimizeMemory);
            w("RtPositionsMb", RtPositionsMb);
            w("RtFastTrace", RtFastTrace);
            w("VisualProfile", VisualProfile);
            w("DrawScale", DrawScale);
            w("CrowdDensity", CrowdDensity);
            w("TrafficDensity", TrafficDensity);
            wb("FmaSplit", FmaSplit);
            wb("HairTileShadows", HairTileShadows);
            wb("WeatherFix", WeatherFix);
            w("MotionBlur", MotionBlur);
            w("DepthOfField", DepthOfField);
            w("Vignette", Vignette);
            w("AimVignette", AimVignette);
            w("DarkEdges", DarkEdges);
            w("HeatHaze", HeatHaze);
            w("GameLanguage", GameLanguage);
            wb("UltimateEdition", UltimateEdition);
            wb("ViceCityPack", ViceCityPack);
            wb("EnableWorldSmith", EnableWorldSmith);
            w("SubrenderWorkers", SubrenderWorkers);
            wb("SkipIntro", SkipIntro);
            wb("AsyncCompute", AsyncCompute);
            wb("LazyPipelines", LazyPipelines);
            wb("ParachuteGuard", ParachuteGuard);
            wb("AutoMinimize", AutoMinimize);
            wb("AboveNormalPriority", AboveNormalPriority);
            wb("GpuCrashDiagnostics", GpuCrashDiagnostics);
            wb("NvHeapPrompted", NvHeapPrompted);
            w("DsInput", DsInput);
            wb("DsTriggers", DsTriggers);
            w("DsTriggerStrength", DsTriggerStrength);
            wb("DsHaptics", DsHaptics);
            w("ExtraSwitches", ExtraSwitches);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
    }

    public sealed class MainWindow : Window
    {
        private readonly string _rootDir;
        private readonly string _engineDir;
        private readonly string _engineExe;
        private readonly string _configPath;
        private readonly ShadderConfig _cfg;

        private readonly List<BitmapImage> _artworkImages = new List<BitmapImage>();
        private int _thumbScrollOffset = 0;
        private Image _heroBg;
        private Border _subpageBackdrop;
        private ContentControl _pageHost;
        private readonly Dictionary<string, Border> _navItems = new Dictionary<string, Border>();
        private readonly Dictionary<string, TextBlock> _navLabels = new Dictionary<string, TextBlock>();
        private readonly Dictionary<string, UIElement> _pages = new Dictionary<string, UIElement>();
        private string _activePage = "home";

        // Full-window Compiling Pipelines overlay (matches Shader Compilation Progress Screen.png!)
        private Grid _prepOverlay;
        private TextBlock _prepTitle, _prepSubtitle, _prepPctText, _prepCountText, _prepElapsedText;
        private Border _prepBarTrack, _prepBarFill;
        private TextBlock[] _prepStepStatus = new TextBlock[4];
        private Border[] _prepStepRows = new Border[4];
        private Ellipse[] _prepStepDots = new Ellipse[4];
        private Button _prepCancelBtn;
        private Process _prepProc;
        private DateTime _prepStartUtc;
        private bool _prepBalanced;

        private TextBlock _sidebarVersionText;
        private Ellipse _sidebarStatusDot;
        private TextBlock _barStatusTitle;
        private TextBlock _barStatusSub;
        private Ellipse _barStatusDot;
        private TextBlock _barRamSub;
        private TextBlock _heroProfileBadge;
        private Button _playBtn;
        private Button _stopBtn;
        private Border _toastBanner;
        private TextBlock _toastText;
        private StackPanel _thumbStripHost;

        private Process _runningProc;
        private DateTime _sessionStartUtc;
        private DispatcherTimer _sessionTimer;

        private TextBlock _telAvgFps, _telP95Ms, _telPeakVram, _telDuration, _telRawSummary;
        private StackPanel _sessionHistoryHost;
        private WrapPanel _healthPanel;

        private readonly Dictionary<string, Border> _presetCards = new Dictionary<string, Border>();
        private readonly List<Action> _syncActions = new List<Action>();

        private static SolidColorBrush B(string hex)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush AccentGrad()
        {
            var g = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 0.35),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(Color.FromRgb(255, 46, 147), 0.0),
                    new GradientStop(Color.FromRgb(236, 36, 128), 0.58),
                    new GradientStop(Color.FromRgb(192, 38, 211), 1.0)
                }
            };
            g.Freeze();
            return g;
        }

        // Crisp vector icon paths (16x16 coordinate space) — zero missing font glyphs!
        private static UIElement VecIcon(string pathData, string colorHex, double size = 16, double stroke = 1.65, bool fill = false)
        {
            var p = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                StrokeThickness = fill ? 0 : stroke,
                Stroke = fill ? null : B(colorHex),
                Fill = fill ? B(colorHex) : null,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            return p;
        }

        private const string ICO_HOME = "M 2,8 L 8,2.5 L 14,8 M 3.8,7 V 13.5 H 12.2 V 7 M 6.5,13.5 V 9.8 H 9.5 V 13.5";
        private const string ICO_SLIDERS = "M 2,4 H 14 M 2,8 H 14 M 2,12 H 14 M 5,2.5 V 5.5 M 11,6.5 V 9.5 M 6.5,10.5 V 13.5";
        private const string ICO_DISPLAY = "M 2,3 H 14 V 10.5 H 2 Z M 6,13.5 H 10 M 8,10.5 V 13.5";
        private const string ICO_LAYERS = "M 8,2 L 14,5.5 L 8,9 L 2,5.5 Z M 2,8.5 L 8,12 L 14,8.5 M 2,11.3 L 8,14.8 L 14,11.3";
        private const string ICO_SUN = "M 8,5 A 3,3 0 1 0 8,11 A 3,3 0 1 0 8,5 M 8,1.5 V 3 M 8,13 V 14.5 M 1.5,8 H 3 M 13,8 H 14.5 M 3.4,3.4 L 4.5,4.5 M 11.5,11.5 L 12.6,12.6 M 12.6,3.4 L 11.5,4.5 M 4.5,11.5 L 3.4,12.6";
        private const string ICO_CPU = "M 4.5,4.5 H 11.5 V 11.5 H 4.5 Z M 6.5,2 V 4.5 M 9.5,2 V 4.5 M 6.5,11.5 V 14 M 9.5,11.5 V 14 M 2,6.5 H 4.5 M 2,9.5 H 4.5 M 11.5,6.5 H 14 M 11.5,9.5 H 14";
        private const string ICO_CHART = "M 2.5,13.5 H 14 M 3.5,11 L 6.5,7.5 L 9.5,9.5 L 13.5,4";
        private const string ICO_FOLDER = "M 2,4 H 6.5 L 8,5.8 H 14 V 13 H 2 Z";
        private const string ICO_PLAY = "M 4,2.5 L 13.5,8 L 4,13.5 Z";
        private const string ICO_STOP = "M 3.5,3.5 H 12.5 V 12.5 H 3.5 Z";
        private const string ICO_RAM = "M 2,5.5 H 14 V 11 H 2 Z M 4.5,11 V 13 M 7,11 V 13 M 9.5,11 V 13 M 12,11 V 13 M 5,7.5 V 9 M 8,7.5 V 9 M 11,7.5 V 9";
        private const string ICO_WIN = "M 2,3.2 L 7.4,2.4 V 7.4 H 2 Z M 8.4,2.3 L 14,1.5 V 7.4 H 8.4 Z M 2,8.4 H 7.4 V 13.4 L 2,12.6 Z M 8.4,8.4 H 14 V 14.3 L 8.4,13.5 Z";
        private const string ICO_SPARK = "M 8,1.5 L 9.6,6.4 L 14.5,8 L 9.6,9.6 L 8,14.5 L 6.4,9.6 L 1.5,8 L 6.4,6.4 Z";

        public MainWindow()
        {
            _rootDir = AppDomain.CurrentDomain.BaseDirectory;
            _engineDir = System.IO.Path.Combine(_rootDir, "engine");
            _engineExe = System.IO.Path.Combine(_engineDir, "shadder-v10-engine.exe");
            _configPath = System.IO.Path.Combine(_rootDir, "shadder-v10.ini");
            _cfg = new ShadderConfig();
            _cfg.Load(_configPath);

            Title = "SHADDER v10 — GTA VI PC Runtime";
            Width = 1280;
            Height = 760;
            MinWidth = 1140;
            MinHeight = 690;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");

            ApplyGlassResources();
            TryLoadWindowIcon();
            LoadArtworks();
            BuildShell();
            SelectArtwork(_cfg.SelectedArtwork, false);
            SelectPage("home");
            UpdateHeroProfileSummary();

            _sessionTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _sessionTimer.Tick += (s, e) => TickStatus();
            _sessionTimer.Start();

            Closing += (s, e) =>
            {
                _cfg.Save(_configPath);
                try { if (_prepProc != null && !_prepProc.HasExited) _prepProc.Kill(); } catch { }
            };

            Loaded += (s, e) => CheckNvidiaShaderHeapOnceAsync();
        }

        private void CheckNvidiaShaderHeapOnceAsync()
        {
            if (!HardwareInfo.Current.IsNvidia || _cfg.NvHeapPrompted || !File.Exists(_engineExe)) return;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var p = Process.Start(new ProcessStartInfo
                    {
                        FileName = _engineExe,
                        Arguments = "nvprofile",
                        WorkingDirectory = _engineDir,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                    if (p == null) return;
                    p.WaitForExit(10000);
                    int code = p.ExitCode;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (code == 0 || code == 3)
                        {
                            _cfg.NvHeapPrompted = true;
                            _cfg.Save(_configPath);
                            if (code == 0) Toast("NVIDIA 1 GB Shader Heap applied automatically!");
                        }
                        else if (code == 2)
                        {
                            _cfg.NvHeapPrompted = true;
                            _cfg.Save(_configPath);
                            var res = MessageBox.Show(
                                this,
                                "SHADDER v10 detected an NVIDIA GPU.\n\nApply the recommended one-time NVIDIA 1 GB Shader Heap driver profile now?\n\nThis prevents shader/pipeline crashes on NVIDIA drivers and only requires Windows Administrator approval once. (You can also run it anytime under Tools & Telemetry.)",
                                "SHADDER v10 — One-Time NVIDIA Driver Setup",
                                MessageBoxButton.YesNo,
                                MessageBoxImage.Information);
                            if (res == MessageBoxResult.Yes)
                            {
                                try
                                {
                                    Process.Start(new ProcessStartInfo
                                    {
                                        FileName = _engineExe,
                                        Arguments = "nvprofile",
                                        WorkingDirectory = _engineDir,
                                        UseShellExecute = true,
                                        Verb = "runas"
                                    });
                                    Toast("Applied one-time NVIDIA 1 GB Shader Heap profile!");
                                }
                                catch (Exception ex) { Toast("NVIDIA Shader Heap cancelled: " + ex.Message); }
                            }
                        }
                    }));
                }
                catch { }
            });
        }

        private void ApplyGlassResources()
        {
            // Dark Glassmorphic ComboBox, Neon-Magenta Pill ToggleSwitch, and Slim Dark ScrollBar
            const string xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

  <!-- Slim Dark ScrollBar -->
  <Style TargetType='{x:Type ScrollBar}'>
    <Setter Property='Width' Value='8'/>
    <Setter Property='MinWidth' Value='8'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type ScrollBar}'>
          <Grid Background='Transparent' Margin='1,4,1,4'>
            <Track x:Name='PART_Track' IsDirectionReversed='True'>
              <Track.Thumb>
                <Thumb>
                  <Thumb.Template>
                    <ControlTemplate TargetType='{x:Type Thumb}'>
                      <Border x:Name='thumbBd' Background='#453564' CornerRadius='4'/>
                      <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                          <Setter TargetName='thumbBd' Property='Background' Value='#FF2E93'/>
                        </Trigger>
                        <Trigger Property='IsDragging' Value='True'>
                          <Setter TargetName='thumbBd' Property='Background' Value='#FF55B0'/>
                        </Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Dark Glassmorphic ComboBoxItem -->
  <Style TargetType='{x:Type ComboBoxItem}'>
    <Setter Property='Foreground' Value='#F3EEFF'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Padding' Value='12,8,12,8'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type ComboBoxItem}'>
          <Border x:Name='itemBd' Background='{TemplateBinding Background}' CornerRadius='7' Margin='4,2,4,2' Padding='{TemplateBinding Padding}'>
            <ContentPresenter VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsHighlighted' Value='True'>
              <Setter TargetName='itemBd' Property='Background' Value='#FF2E93'/>
              <Setter Property='Foreground' Value='#FFFFFF'/>
            </Trigger>
            <Trigger Property='IsSelected' Value='True'>
              <Setter TargetName='itemBd' Property='Background' Value='#40FF2E93'/>
              <Setter Property='Foreground' Value='#FFFFFF'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Dark Glassmorphic ComboBox -->
  <Style TargetType='{x:Type ComboBox}'>
    <Setter Property='Foreground' Value='#F8F5FF'/>
    <Setter Property='Background' Value='#1A132B'/>
    <Setter Property='BorderBrush' Value='#3D2C5C'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Height' Value='36'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='SnapsToDevicePixels' Value='True'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type ComboBox}'>
          <Grid>
            <ToggleButton x:Name='ToggleBtn' Focusable='False'
                          IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'
                          ClickMode='Press'>
              <ToggleButton.Template>
                <ControlTemplate TargetType='{x:Type ToggleButton}'>
                  <Border x:Name='bd' Background='#1C152E' BorderBrush='#3F2E60' BorderThickness='1' CornerRadius='9'>
                    <Grid>
                      <Grid.ColumnDefinitions>
                        <ColumnDefinition Width='*'/>
                        <ColumnDefinition Width='30'/>
                      </Grid.ColumnDefinitions>
                      <Path Grid.Column='1' Data='M 0,0 L 4.5,4.5 L 9,0' Stroke='#C8BEE2' StrokeThickness='1.6'
                            StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'
                            HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Grid>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                      <Setter TargetName='bd' Property='BorderBrush' Value='#FF2E93'/>
                      <Setter TargetName='bd' Property='Background' Value='#241A3B'/>
                    </Trigger>
                    <Trigger Property='IsChecked' Value='True'>
                      <Setter TargetName='bd' Property='BorderBrush' Value='#FF2E93'/>
                      <Setter TargetName='bd' Property='Background' Value='#261B40'/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}'
                              ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'
                              Margin='12,0,32,0' VerticalAlignment='Center' HorizontalAlignment='Left'/>
            <Popup x:Name='PART_Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}'
                   AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
              <Border MinWidth='{TemplateBinding ActualWidth}' MaxHeight='260' Margin='0,4,0,0'
                      Background='#F6140E22' BorderBrush='#FF2E93' BorderThickness='1' CornerRadius='10' Padding='0,4,0,4'>
                <ScrollViewer VerticalScrollBarVisibility='Auto'>
                  <StackPanel IsItemsHost='True'/>
                </ScrollViewer>
              </Border>
            </Popup>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Neon Magenta Pill Toggle Switch -->
  <Style x:Key='PillSwitch' TargetType='{x:Type CheckBox}'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Width' Value='46'/>
    <Setter Property='Height' Value='24'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type CheckBox}'>
          <Border x:Name='track' Width='46' Height='24' CornerRadius='12'
                  Background='#261C3B' BorderBrush='#48356C' BorderThickness='1'>
            <Ellipse x:Name='knob' Width='18' Height='18' Fill='#D8D0EC'
                     HorizontalAlignment='Left' VerticalAlignment='Center' Margin='2.5,0,0,0'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='track' Property='Background' Value='#FF2E93'/>
              <Setter TargetName='track' Property='BorderBrush' Value='#FF6BB5'/>
              <Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/>
              <Setter TargetName='knob' Property='Margin' Value='0,0,2.5,0'/>
              <Setter TargetName='knob' Property='Fill' Value='#FFFFFF'/>
            </Trigger>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='track' Property='BorderBrush' Value='#FF4DA6'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
            try
            {
                var rd = (ResourceDictionary)XamlReader.Parse(xaml);
                Resources.MergedDictionaries.Add(rd);
            }
            catch { }
        }

        private void TryLoadWindowIcon()
        {
            try
            {
                string icoPath = System.IO.Path.Combine(_rootDir, "assets", "shadder.ico");
                if (File.Exists(icoPath))
                {
                    Icon = BitmapFrame.Create(new Uri(icoPath, UriKind.Absolute));
                    return;
                }
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("shadder.ico"))
                {
                    if (s != null) Icon = BitmapFrame.Create(s);
                }
            }
            catch { }
        }

        private BitmapImage LoadLogoImage()
        {
            try
            {
                string pngPath = System.IO.Path.Combine(_rootDir, "assets", "shadder_logo_transparent.png");
                if (File.Exists(pngPath))
                {
                    byte[] raw = File.ReadAllBytes(pngPath);
                    using (var ms = new MemoryStream(raw))
                    {
                        var bi = new BitmapImage();
                        bi.BeginInit();
                        bi.StreamSource = ms;
                        bi.DecodePixelWidth = 140;
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.EndInit();
                        bi.Freeze();
                        return bi;
                    }
                }
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("shadder_logo_transparent.png"))
                {
                    if (s != null)
                    {
                        var bi = new BitmapImage();
                        bi.BeginInit();
                        bi.StreamSource = s;
                        bi.DecodePixelWidth = 140;
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.EndInit();
                        bi.Freeze();
                        return bi;
                    }
                }
            }
            catch { }
            return null;
        }

        private void LoadArtworks()
        {
            try
            {
                string artDir = System.IO.Path.Combine(_rootDir, "assets", "artworks");
                if (Directory.Exists(artDir))
                {
                    var files = Directory.GetFiles(artDir, "*.jpg")
                        .Concat(Directory.GetFiles(artDir, "*.png"))
                        .OrderBy(f =>
                        {
                            var m = Regex.Match(System.IO.Path.GetFileNameWithoutExtension(f), @"(\d+)\s*$");
                            return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 99;
                        })
                        .ToList();
                    foreach (var f in files)
                    {
                        try
                        {
                            byte[] raw = File.ReadAllBytes(f);
                            using (var ms = new MemoryStream(raw))
                            {
                                var bi = new BitmapImage();
                                bi.BeginInit();
                                bi.StreamSource = ms;
                                bi.DecodePixelWidth = 1440;
                                bi.CacheOption = BitmapCacheOption.OnLoad;
                                bi.EndInit();
                                bi.Freeze();
                                _artworkImages.Add(bi);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private void BuildShell()
        {
            var outer = new Border
            {
                CornerRadius = new CornerRadius(18),
                Background = B("#0B0812"),
                BorderBrush = B("#2E2346"),
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };

            var masterGrid = new Grid();

            var mainCols = new Grid();
            mainCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(238) });
            mainCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var rightHost = new Grid { ClipToBounds = true };
            Grid.SetColumn(rightHost, 1);

            _heroBg = new Image
            {
                Stretch = Stretch.UniformToFill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(_heroBg, BitmapScalingMode.HighQuality);
            rightHost.Children.Add(_heroBg);

            var leftScrim = new Border
            {
                IsHitTestVisible = false,
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5),
                    EndPoint = new Point(0.86, 0.5),
                    GradientStops = new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(232, 12, 8, 20), 0.0),
                        new GradientStop(Color.FromArgb(165, 16, 10, 28), 0.44),
                        new GradientStop(Color.FromArgb(24, 16, 10, 28), 1.0)
                    }
                }
            };
            rightHost.Children.Add(leftScrim);

            var bottomScrim = new Border
            {
                IsHitTestVisible = false,
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0.25),
                    EndPoint = new Point(0.5, 1.0),
                    GradientStops = new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(0, 11, 8, 18), 0.0),
                        new GradientStop(Color.FromArgb(178, 11, 8, 18), 0.72),
                        new GradientStop(Color.FromArgb(244, 11, 8, 18), 1.0)
                    }
                }
            };
            rightHost.Children.Add(bottomScrim);

            _subpageBackdrop = new Border
            {
                Background = B("#E60D0916"),
                Visibility = Visibility.Collapsed
            };
            rightHost.Children.Add(_subpageBackdrop);

            _pageHost = new ContentControl();
            rightHost.Children.Add(_pageHost);

            // Top drag strip + window controls
            var topBar = new Grid { Height = 46, VerticalAlignment = VerticalAlignment.Top };
            var dragArea = new Border { Background = Brushes.Transparent };
            dragArea.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) ToggleMaximize();
                else try { DragMove(); } catch { }
            };
            topBar.Children.Add(dragArea);

            var winBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 4, 14, 0)
            };
            winBtns.Children.Add(MakeChromeBtn("\u2014", false, () => WindowState = WindowState.Minimized));
            winBtns.Children.Add(MakeChromeBtn("\u25A1", false, ToggleMaximize));
            winBtns.Children.Add(MakeChromeBtn("\u2715", true, () => Close()));
            topBar.Children.Add(winBtns);
            rightHost.Children.Add(topBar);

            // Toast pill
            _toastBanner = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 14, 0, 0),
                Padding = new Thickness(20, 10, 20, 10),
                CornerRadius = new CornerRadius(20),
                Background = B("#F2171028"),
                BorderBrush = B("#FF2E93"),
                BorderThickness = new Thickness(1),
                Opacity = 0,
                IsHitTestVisible = false,
                Effect = new DropShadowEffect { Color = Color.FromRgb(255, 46, 147), BlurRadius = 18, ShadowDepth = 0, Opacity = 0.45 }
            };
            _toastText = new TextBlock { Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.SemiBold };
            _toastBanner.Child = _toastText;
            rightHost.Children.Add(_toastBanner);

            mainCols.Children.Add(rightHost);

            var sidebar = BuildSidebar();
            Grid.SetColumn(sidebar, 0);
            mainCols.Children.Add(sidebar);

            masterGrid.Children.Add(mainCols);

            // Full-window Compiling Pipelines Screen (hidden until Pre-Warm runs!)
            _prepOverlay = BuildPrepOverlay();
            _prepOverlay.Visibility = Visibility.Collapsed;
            masterGrid.Children.Add(_prepOverlay);

            _pages["home"] = BuildHomePage();
            _pages["presets"] = BuildPresetsPage();
            _pages["display"] = BuildDisplayPage();
            _pages["textures"] = BuildTexturesPage();
            _pages["lighting"] = BuildLightingPage();
            _pages["engine"] = BuildEngineModsPage();
            _pages["telemetry"] = BuildTelemetryPage();
            _pages["tools"] = BuildToolsPage();

            outer.Child = masterGrid;
            Content = outer;
        }

        private Grid BuildPrepOverlay()
        {
            var g = new Grid { Background = B("#0C0815"), ClipToBounds = true };

            if (_artworkImages.Count > 0)
            {
                var bgImg = new Image
                {
                    Source = _artworkImages[_artworkImages.Count - 1],
                    Stretch = Stretch.UniformToFill,
                    Opacity = 0.34
                };
                RenderOptions.SetBitmapScalingMode(bgImg, BitmapScalingMode.HighQuality);
                g.Children.Add(bgImg);
            }

            // Neon sunset dark glass scrim
            g.Children.Add(new Border
            {
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0),
                    EndPoint = new Point(0.5, 1),
                    GradientStops = new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(200, 14, 9, 24), 0.0),
                        new GradientStop(Color.FromArgb(228, 12, 8, 22), 0.55),
                        new GradientStop(Color.FromArgb(248, 10, 6, 18), 1.0)
                    }
                }
            });

            // Top bar with crisp angular S logo + SHADDER v10 + window controls
            var top = new Grid { Height = 64, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(28, 10, 16, 0) };
            top.MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var logo = LoadLogoImage();
            if (logo != null)
            {
                var img = new Image { Source = logo, Width = 34, Height = 34, Margin = new Thickness(0, 0, 12, 0) };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                brand.Children.Add(img);
            }
            brand.Children.Add(new TextBlock { Text = "SHADDER ", Foreground = Brushes.White, FontSize = 19, FontWeight = FontWeights.ExtraBold, VerticalAlignment = VerticalAlignment.Center });
            brand.Children.Add(new TextBlock { Text = "v10", Foreground = B("#FF2E93"), FontSize = 18, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            top.Children.Add(brand);
            g.Children.Add(top);

            // Center compiling stack (exact match to Shader Compilation Progress Screen.png!)
            var center = new StackPanel
            {
                Width = 760,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 20, 0, 0)
            };
            _prepTitle = new TextBlock
            {
                Text = "Compiling Pipelines",
                Foreground = Brushes.White,
                FontSize = 36,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            center.Children.Add(_prepTitle);
            _prepSubtitle = new TextBlock
            {
                Text = "Building shaders and graphics pipelines...",
                Foreground = B("#C5BEDD"),
                FontSize = 15,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 28)
            };
            center.Children.Add(_prepSubtitle);

            // Bar + Percentage row
            var barRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });

            _prepBarTrack = new Border
            {
                Height = 14,
                CornerRadius = new CornerRadius(7),
                Background = B("#55261A3D"),
                BorderBrush = B("#55FF2E93"),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            _prepBarFill = new Border
            {
                Width = 24,
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(7),
                Background = AccentGrad(),
                Effect = new DropShadowEffect { Color = Color.FromRgb(255, 46, 147), BlurRadius = 18, ShadowDepth = 0, Opacity = 0.85 }
            };
            _prepBarTrack.Child = _prepBarFill;
            Grid.SetColumn(_prepBarTrack, 0);
            barRow.Children.Add(_prepBarTrack);

            _prepPctText = new TextBlock
            {
                Text = "0%",
                Foreground = Brushes.White,
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_prepPctText, 1);
            barRow.Children.Add(_prepPctText);
            center.Children.Add(barRow);

            // Count + Elapsed row
            var metaRow = new Grid { Margin = new Thickness(2, 0, 78, 30) };
            _prepCountText = new TextBlock { Text = "Starting engine...", Foreground = B("#D4CEE8"), FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Left };
            _prepElapsedText = new TextBlock { Text = "Elapsed 00:00:00", Foreground = B("#B4ACC8"), FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Right };
            metaRow.Children.Add(_prepCountText);
            metaRow.Children.Add(_prepElapsedText);
            center.Children.Add(metaRow);

            // 4 Milestone Step Rows
            string[] stepNames = { "Compiling shaders", "Building pipelines", "Optimizing cache", "Finalizing" };
            for (int i = 0; i < 4; i++)
            {
                var rowBd = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(18, 14, 18, 14),
                    Margin = new Thickness(0, 0, 0, 8),
                    Background = B("#40161026"),
                    BorderBrush = B("#26FFFFFF"),
                    BorderThickness = new Thickness(1)
                };
                var rg = new Grid();
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var dot = new Ellipse { Width = 16, Height = 16, Stroke = B("#786E96"), StrokeThickness = 2, Fill = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left };
                Grid.SetColumn(dot, 0);
                rg.Children.Add(dot);

                var lbl = new TextBlock { Text = stepNames[i], Foreground = Brushes.White, FontSize = 14.5, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(lbl, 1);
                rg.Children.Add(lbl);

                var st = new TextBlock { Text = "Pending", Foreground = B("#968CB3"), FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(st, 2);
                rg.Children.Add(st);

                rowBd.Child = rg;
                _prepStepRows[i] = rowBd;
                _prepStepDots[i] = dot;
                _prepStepStatus[i] = st;
                center.Children.Add(rowBd);
            }

            _prepCancelBtn = MakeGlassButton("Cancel & Return", 170, 42, CancelShaderPrep);
            _prepCancelBtn.HorizontalAlignment = HorizontalAlignment.Center;
            _prepCancelBtn.Margin = new Thickness(0, 22, 0, 0);
            center.Children.Add(_prepCancelBtn);

            g.Children.Add(center);
            return g;
        }

        private void SetPrepStepState(int activeIndex, string activeText)
        {
            for (int i = 0; i < 4; i++)
            {
                if (i < activeIndex)
                {
                    _prepStepRows[i].Background = B("#38152922");
                    _prepStepRows[i].BorderBrush = B("#554ADE80");
                    _prepStepDots[i].Stroke = B("#4ADE80");
                    _prepStepDots[i].Fill = B("#4ADE80");
                    _prepStepStatus[i].Text = "Done";
                    _prepStepStatus[i].Foreground = B("#4ADE80");
                }
                else if (i == activeIndex)
                {
                    _prepStepRows[i].Background = B("#7828133A");
                    _prepStepRows[i].BorderBrush = B("#FF2E93");
                    _prepStepDots[i].Stroke = B("#FF2E93");
                    _prepStepDots[i].Fill = B("#55FF2E93");
                    _prepStepStatus[i].Text = activeText;
                    _prepStepStatus[i].Foreground = B("#FF5CB0");
                }
                else
                {
                    _prepStepRows[i].Background = B("#35140E22");
                    _prepStepRows[i].BorderBrush = B("#22FFFFFF");
                    _prepStepDots[i].Stroke = B("#6E658C");
                    _prepStepDots[i].Fill = Brushes.Transparent;
                    _prepStepStatus[i].Text = "Pending";
                    _prepStepStatus[i].Foreground = B("#8A80A8");
                }
            }
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private Button MakeChromeBtn(string glyph, bool danger, Action onClick)
        {
            var btn = new Button
            {
                Content = glyph,
                Width = 34,
                Height = 28,
                Margin = new Thickness(4, 0, 0, 0),
                Foreground = B("#EDE7FA"),
                Background = B("#360D0916"),
                BorderThickness = new Thickness(0),
                FontSize = 12,
                Cursor = Cursors.Hand
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            var trig = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trig.Setters.Add(new Setter(Border.BackgroundProperty, danger ? B("#E11D48") : B("#662D2047"), "bd"));
            tpl.Triggers.Add(trig);
            btn.Template = tpl;
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private Border BuildSidebar()
        {
            var shell = new Border
            {
                Background = new LinearGradientBrush(Color.FromRgb(14, 10, 22), Color.FromRgb(9, 6, 15), 90),
                BorderBrush = B("#261C3A"),
                BorderThickness = new Thickness(0, 0, 1, 0)
            };

            var dock = new DockPanel { Margin = new Thickness(16, 22, 16, 18) };

            // Brand Header with crisp borderless transparent Angular Neon Magenta S
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 28), Background = Brushes.Transparent };
            brand.MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };
            var logoImg = LoadLogoImage();
            if (logoImg != null)
            {
                var img = new Image
                {
                    Source = logoImg,
                    Width = 36,
                    Height = 36,
                    Margin = new Thickness(0, 0, 11, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                brand.Children.Add(img);
            }
            var brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock { Text = "SHADDER ", Foreground = Brushes.White, FontSize = 18.5, FontWeight = FontWeights.ExtraBold });
            titleRow.Children.Add(new TextBlock { Text = "v10", Foreground = B("#FF2E93"), FontSize = 16.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 1) });
            brandText.Children.Add(titleRow);
            brandText.Children.Add(new TextBlock { Text = "GTA VI Runtime & Optimizer", Foreground = B("#8F86AD"), FontSize = 10.5, Margin = new Thickness(0, 1, 0, 0) });
            brand.Children.Add(brandText);
            DockPanel.SetDock(brand, Dock.Top);
            dock.Children.Add(brand);

            // Bottom version pill
            var footer = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 12, 0, 2) };
            _sidebarStatusDot = new Ellipse { Width = 8, Height = 8, Fill = B("#4ADE80"), Margin = new Thickness(0, 0, 9, 0) };
            _sidebarVersionText = new TextBlock { Text = "v10.0", Foreground = B("#B4ACC8"), FontSize = 12, FontWeight = FontWeights.Medium };
            footer.Children.Add(_sidebarStatusDot);
            footer.Children.Add(_sidebarVersionText);
            DockPanel.SetDock(footer, Dock.Bottom);
            dock.Children.Add(footer);

            // Navigation items with crisp vector icons
            var nav = new StackPanel();
            nav.Children.Add(MakeNavRow("home", ICO_HOME, "Home"));
            nav.Children.Add(MakeNavRow("presets", ICO_SLIDERS, "Presets"));
            nav.Children.Add(MakeNavRow("display", ICO_DISPLAY, "Display & Upscaling"));
            nav.Children.Add(MakeNavRow("textures", ICO_LAYERS, "Textures & VRAM"));
            nav.Children.Add(MakeNavRow("lighting", ICO_SUN, "Lighting & Visuals"));
            nav.Children.Add(MakeNavRow("engine", ICO_CPU, "Engine & Mods"));
            nav.Children.Add(MakeNavRow("telemetry", ICO_CHART, "Session Telemetry"));
            nav.Children.Add(new Border { Height = 1, Background = B("#211934"), Margin = new Thickness(8, 12, 8, 12) });
            nav.Children.Add(MakeNavRow("tools", ICO_FOLDER, "Tools & Paths"));

            dock.Children.Add(nav);
            shell.Child = dock;
            return shell;
        }

        private Border MakeNavRow(string id, string iconData, string label)
        {
            var pill = new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 5),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var icHost = new Border { Width = 18, Height = 18, Margin = new Thickness(0, 0, 12, 0), Child = VecIcon(iconData, "#C8C0DF", 15, 1.55) };
            row.Children.Add(icHost);
            var txt = new TextBlock
            {
                Text = label,
                Foreground = B("#C8C0DF"),
                FontSize = 13.2,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(txt);
            pill.Child = row;
            pill.MouseEnter += (s, e) => { if (_activePage != id) pill.Background = B("#16FFFFFF"); };
            pill.MouseLeave += (s, e) => { if (_activePage != id) pill.Background = Brushes.Transparent; };
            pill.MouseLeftButtonUp += (s, e) => SelectPage(id);
            _navItems[id] = pill;
            _navLabels[id] = txt;
            return pill;
        }

        private void SelectPage(string id)
        {
            if (!_pages.ContainsKey(id)) return;
            _activePage = id;
            _subpageBackdrop.Visibility = id == "home" ? Visibility.Collapsed : Visibility.Visible;

            var page = _pages[id];
            page.Opacity = 0;
            _pageHost.Content = page;
            page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

            foreach (var kv in _navItems)
            {
                bool active = kv.Key == id;
                if (active)
                {
                    kv.Value.Background = new LinearGradientBrush(Color.FromArgb(165, 236, 36, 128), Color.FromArgb(48, 126, 34, 206), 0);
                    kv.Value.BorderBrush = B("#99FF4DA6");
                    kv.Value.Effect = new DropShadowEffect { Color = Color.FromRgb(255, 46, 147), BlurRadius = 16, ShadowDepth = 0, Opacity = 0.4 };
                    _navLabels[kv.Key].Foreground = Brushes.White;
                    _navLabels[kv.Key].FontWeight = FontWeights.SemiBold;
                }
                else
                {
                    kv.Value.Background = Brushes.Transparent;
                    kv.Value.BorderBrush = Brushes.Transparent;
                    kv.Value.Effect = null;
                    _navLabels[kv.Key].Foreground = B("#B8B0CF");
                    _navLabels[kv.Key].FontWeight = FontWeights.Medium;
                }
            }
            if (id == "telemetry") RefreshTelemetryUI();
            if (id == "engine") RefreshHealthPanel();
            if (id == "presets") HighlightPresetCard(_cfg.Preset);
            if (id == "home") UpdateHeroProfileSummary();
        }

        private void SelectArtwork(int index, bool animate)
        {
            if (_artworkImages.Count == 0) return;
            if (index < 0) index = _artworkImages.Count - 1;
            if (index >= _artworkImages.Count) index = 0;
            _cfg.SelectedArtwork = index;

            if (animate)
            {
                _heroBg.Opacity = 0.35;
                _heroBg.Source = _artworkImages[index];
                _heroBg.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 1.0, TimeSpan.FromMilliseconds(240)));
            }
            else
            {
                _heroBg.Source = _artworkImages[index];
            }
            if (_artworkImages.Count > 3)
            {
                if (index < _thumbScrollOffset) _thumbScrollOffset = index;
                else if (index >= _thumbScrollOffset + 3) _thumbScrollOffset = index - 2;
            }
            RebuildThumbStrip();
        }

        private void RebuildThumbStrip()
        {
            if (_thumbStripHost == null) return;
            _thumbStripHost.Children.Clear();
            int total = _artworkImages.Count;
            if (total == 0) return;
            int visible = Math.Min(3, total);
            int start = Math.Max(0, Math.Min(_thumbScrollOffset, total - visible));
            for (int i = start; i < start + visible; i++)
            {
                int idx = i;
                bool active = idx == _cfg.SelectedArtwork;
                var card = new Border
                {
                    Width = 152,
                    Height = 84,
                    CornerRadius = new CornerRadius(11),
                    Margin = new Thickness(0, 0, 12, 0),
                    BorderThickness = new Thickness(active ? 2.2 : 1),
                    BorderBrush = active ? B("#FF2E93") : B("#55FFFFFF"),
                    ClipToBounds = true,
                    Cursor = Cursors.Hand,
                    Effect = active ? new DropShadowEffect { Color = Color.FromRgb(255, 46, 147), BlurRadius = 18, ShadowDepth = 0, Opacity = 0.7 } : null
                };
                var img = new Image { Source = _artworkImages[idx], Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                card.Child = img;
                card.MouseLeftButtonUp += (s, e) => { SelectArtwork(idx, true); _cfg.Save(_configPath); };
                _thumbStripHost.Children.Add(card);
            }
        }

        private UIElement BuildHomePage()
        {
            var g = new Grid { Margin = new Thickness(46, 48, 38, 28) };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var hero = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 22) };

            // Bold GTA VI wordmark with clean line height so 'g' descender never overlaps 'theft'
            var logoBlock = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            Func<string, TextBlock> word = (t) => new TextBlock
            {
                Text = t,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Impact, Arial Black, Segoe UI Black"),
                FontSize = 60,
                FontWeight = FontWeights.Black,
                LineHeight = 62,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.88, Color = Colors.Black }
            };
            var grandTb = word("grand");
            grandTb.Margin = new Thickness(0, 0, 0, 2);
            logoBlock.Children.Add(grandTb);
            logoBlock.Children.Add(word("theft"));
            var autoRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, -2, 0, 0) };
            autoRow.Children.Add(word("auto "));
            autoRow.Children.Add(new TextBlock
            {
                Text = "VI",
                FontFamily = new FontFamily("Georgia, Times New Roman, Impact"),
                FontSize = 74,
                FontWeight = FontWeights.Black,
                Margin = new Thickness(6, -10, 0, 0),
                Foreground = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(0, 1),
                    GradientStops = new GradientStopCollection
                    {
                        new GradientStop(Color.FromRgb(232, 85, 247), 0.0),
                        new GradientStop(Color.FromRgb(255, 46, 147), 0.48),
                        new GradientStop(Color.FromRgb(251, 146, 60), 1.0)
                    }
                },
                Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 0, Opacity = 0.85, Color = Color.FromRgb(255, 46, 147) }
            });
            logoBlock.Children.Add(autoRow);
            hero.Children.Add(logoBlock);

            hero.Children.Add(new TextBlock
            {
                Text = "GTA VI PC Runtime",
                Foreground = Brushes.White,
                FontSize = 30,
                FontStyle = FontStyles.Italic,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 4, 0, 5),
                Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 1, Opacity = 0.78, Color = Colors.Black }
            });
            hero.Children.Add(new TextBlock
            {
                Text = "Optimized Runtime  \u2022  Performance  \u2022  Visual Configuration",
                Foreground = B("#E2DCF5"),
                FontSize = 13.5,
                Margin = new Thickness(0, 0, 0, 12)
            });

            var badgeBorder = new Border
            {
                Background = B("#A6120C20"),
                BorderBrush = B("#55FF2E93"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(13, 6, 13, 6),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 20)
            };
            _heroProfileBadge = new TextBlock { Foreground = B("#F5ECFF"), FontSize = 12, FontWeight = FontWeights.Medium };
            badgeBorder.Child = _heroProfileBadge;
            hero.Children.Add(badgeBorder);

            // CTA Row with crisp vector icons (ZERO broken square glyphs!)
            var ctaRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 22) };
            _playBtn = MakeIconPrimaryButton(ICO_PLAY, true, "Play Game", 188, 50, () => LaunchGame());
            ctaRow.Children.Add(_playBtn);

            var presetsBtn = MakeIconGlassButton(ICO_SLIDERS, false, "Presets  \u2192", 160, 50, () => SelectPage("presets"));
            presetsBtn.Margin = new Thickness(14, 0, 0, 0);
            ctaRow.Children.Add(presetsBtn);

            _stopBtn = MakeIconGlassButton(ICO_STOP, true, "Stop", 112, 50, () => StopGame());
            _stopBtn.Margin = new Thickness(12, 0, 0, 0);
            _stopBtn.BorderBrush = B("#F87171");
            _stopBtn.Visibility = Visibility.Collapsed;
            ctaRow.Children.Add(_stopBtn);
            hero.Children.Add(ctaRow);

            var carouselRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _thumbStripHost = new StackPanel { Orientation = Orientation.Horizontal };
            carouselRow.Children.Add(_thumbStripHost);

            var prevBtn = MakeCircleArrowBtn("\u2039", () => { SelectArtwork(_cfg.SelectedArtwork - 1, true); _cfg.Save(_configPath); });
            var nextBtn = MakeCircleArrowBtn("\u203A", () => { SelectArtwork(_cfg.SelectedArtwork + 1, true); _cfg.Save(_configPath); });
            prevBtn.Margin = new Thickness(6, 0, 8, 0);
            carouselRow.Children.Add(prevBtn);
            carouselRow.Children.Add(nextBtn);
            hero.Children.Add(carouselRow);

            Grid.SetRow(hero, 0);
            g.Children.Add(hero);

            // Bottom Hardware Telemetry Glass Bar with crisp vector icons
            var hw = HardwareInfo.Current;
            var bar = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = B("#D6120D1F"),
                BorderBrush = B("#40FF2E93"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(20, 14, 20, 14),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 24, ShadowDepth = 4, Opacity = 0.55 }
            };
            var barGrid = new Grid();
            for (int i = 0; i < 5; i++) barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var c0 = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _barStatusDot = new Ellipse { Width = 10, Height = 10, Fill = B("#4ADE80"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            var c0t = new StackPanel();
            _barStatusTitle = new TextBlock { Text = "Runtime Ready", Foreground = Brushes.White, FontSize = 13.5, FontWeight = FontWeights.SemiBold };
            _barStatusSub = new TextBlock { Text = "v10.0", Foreground = B("#9E95B8"), FontSize = 11.5 };
            c0t.Children.Add(_barStatusTitle);
            c0t.Children.Add(_barStatusSub);
            c0.Children.Add(_barStatusDot);
            c0.Children.Add(c0t);
            Grid.SetColumn(c0, 0);
            barGrid.Children.Add(c0);

            TextBlock unusedSub;
            var c1 = MakeTelemetryCell(ICO_DISPLAY, "#84CC16", hw.GpuShortName, hw.VramLabel, out unusedSub);
            Grid.SetColumn(c1, 1);
            barGrid.Children.Add(c1);

            var c2 = MakeTelemetryCell(ICO_CPU, "#38BDF8", hw.CpuShortName, hw.LogicalThreads + " Threads", out unusedSub);
            Grid.SetColumn(c2, 2);
            barGrid.Children.Add(c2);

            var c3 = MakeTelemetryCell(ICO_RAM, "#F472B6", hw.RamGb + " GB RAM", hw.AvailRamGb + " GB Available", out _barRamSub);
            Grid.SetColumn(c3, 3);
            barGrid.Children.Add(c3);

            var c4 = MakeTelemetryCell(ICO_WIN, "#60A5FA", hw.OsName, "Agility " + hw.AgilityVersion, out unusedSub, true);
            Grid.SetColumn(c4, 4);
            barGrid.Children.Add(c4);

            bar.Child = barGrid;
            Grid.SetRow(bar, 1);
            g.Children.Add(bar);

            RebuildThumbStrip();
            return g;
        }

        private Border MakeTelemetryCell(string iconPath, string iconColor, string title, string sub, out TextBlock subBlock, bool fillIcon = false)
        {
            var cell = new Border
            {
                BorderBrush = B("#26FFFFFF"),
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(16, 0, 8, 0)
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var icWrap = new Border { Width = 22, Height = 22, Margin = new Thickness(0, 0, 11, 0), Child = VecIcon(iconPath, iconColor, 18, 1.6, fillIcon) };
            sp.Children.Add(icWrap);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = title, Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            subBlock = new TextBlock { Text = sub, Foreground = B("#9E95B8"), FontSize = 11.5 };
            text.Children.Add(subBlock);
            sp.Children.Add(text);
            cell.Child = sp;
            return cell;
        }

        private Button MakeIconPrimaryButton(string iconData, bool fillIcon, string text, double width, double height, Action onClick)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new Border { Margin = new Thickness(0, 0, 10, 0), Child = VecIcon(iconData, "#FFFFFF", 14, 1.8, fillIcon) });
            content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });

            var btn = new Button
            {
                Content = content,
                Width = width,
                Height = height,
                Foreground = Brushes.White,
                Background = AccentGrad(),
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Effect = new DropShadowEffect { Color = Color.FromRgb(255, 46, 147), BlurRadius = 24, ShadowDepth = 0, Opacity = 0.65 }
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            var trig = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trig.Setters.Add(new Setter(OpacityProperty, 0.92));
            tpl.Triggers.Add(trig);
            btn.Template = tpl;
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private Button MakeIconGlassButton(string iconData, bool fillIcon, string text, double width, double height, Action onClick)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new Border { Margin = new Thickness(0, 0, 9, 0), Child = VecIcon(iconData, "#FFFFFF", 15, 1.65, fillIcon) });
            content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });

            var btn = MakeGlassButton("", width, height, onClick);
            btn.Content = content;
            return btn;
        }

        private Button MakeGlassButton(string text, double width, double height, Action onClick)
        {
            var btn = new Button
            {
                Content = text,
                Width = width,
                Height = height,
                Foreground = Brushes.White,
                Background = B("#B819122A"),
                BorderBrush = B("#4DFFFFFF"),
                BorderThickness = new Thickness(1),
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(BorderThicknessProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            var trig = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trig.Setters.Add(new Setter(Border.BackgroundProperty, B("#D82C1D47"), "bd"));
            trig.Setters.Add(new Setter(Border.BorderBrushProperty, B("#FF2E93"), "bd"));
            tpl.Triggers.Add(trig);
            btn.Template = tpl;
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private Button MakeCircleArrowBtn(string glyph, Action onClick)
        {
            var btn = new Button
            {
                Content = glyph,
                Width = 36,
                Height = 36,
                Foreground = Brushes.White,
                Background = B("#B4161024"),
                BorderBrush = B("#48FFFFFF"),
                BorderThickness = new Thickness(1),
                FontSize = 19,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(18));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(BorderThicknessProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(MarginProperty, new Thickness(0, -3, 0, 0));
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            var trig = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trig.Setters.Add(new Setter(Border.BorderBrushProperty, B("#FF2E93"), "bd"));
            trig.Setters.Add(new Setter(Border.BackgroundProperty, B("#D028193E"), "bd"));
            tpl.Triggers.Add(trig);
            btn.Template = tpl;
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private ScrollViewer MakeSubPage(string title, string subtitle, out StackPanel body)
        {
            var sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0, 46, 0, 0)
            };
            body = new StackPanel { Margin = new Thickness(40, 8, 40, 38) };
            body.Children.Add(new TextBlock { Text = title, Foreground = Brushes.White, FontSize = 25, FontWeight = FontWeights.Bold });
            body.Children.Add(new TextBlock { Text = subtitle, Foreground = B("#A69BC2"), FontSize = 13, Margin = new Thickness(0, 5, 0, 22), TextWrapping = TextWrapping.Wrap });
            sv.Content = body;
            return sv;
        }

        private Border MakeCard(string heading, out StackPanel content)
        {
            var card = new Border
            {
                Background = B("#D4140F22"),
                BorderBrush = B("#32254C"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(15),
                Padding = new Thickness(24, 20, 24, 14),
                Margin = new Thickness(0, 0, 0, 18)
            };
            content = new StackPanel();
            if (!string.IsNullOrEmpty(heading))
            {
                content.Children.Add(new TextBlock
                {
                    Text = heading,
                    Foreground = B("#FF4DA6"),
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 0, 0, 14)
                });
            }
            card.Child = content;
            return card;
        }

        private Border MakeComboRow(string label, string hint, string[] options, Func<string> getter, Action<string> setter)
        {
            var wrap = new Border
            {
                BorderBrush = B("#16FFFFFF"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 9, 0, 12)
            };
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });

            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0) };
            left.Children.Add(new TextBlock { Text = label, Foreground = Brushes.White, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
            if (!string.IsNullOrEmpty(hint))
                left.Children.Add(new TextBlock { Text = hint, Foreground = B("#9B91B8"), FontSize = 11.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), LineHeight = 16.5 });
            Grid.SetColumn(left, 0);
            row.Children.Add(left);

            var cb = new ComboBox();
            foreach (var o in options) cb.Items.Add(o);
            bool syncing = false;
            Action sync = () =>
            {
                syncing = true;
                string v = getter();
                if (!cb.Items.Contains(v)) cb.Items.Add(v);
                cb.SelectedItem = v;
                syncing = false;
            };
            sync();
            _syncActions.Add(sync);
            cb.SelectionChanged += (s, e) =>
            {
                if (syncing || cb.SelectedItem == null) return;
                setter(cb.SelectedItem.ToString());
                _cfg.Save(_configPath);
                UpdateHeroProfileSummary();
            };
            Grid.SetColumn(cb, 1);
            row.Children.Add(cb);
            wrap.Child = row;
            return wrap;
        }

        private Border MakeToggleRow(string label, string hint, Func<bool> getter, Action<bool> setter)
        {
            var wrap = new Border
            {
                BorderBrush = B("#16FFFFFF"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 10, 0, 13)
            };
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0) };
            left.Children.Add(new TextBlock { Text = label, Foreground = Brushes.White, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
            if (!string.IsNullOrEmpty(hint))
                left.Children.Add(new TextBlock { Text = hint, Foreground = B("#9B91B8"), FontSize = 11.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), LineHeight = 16.5 });
            Grid.SetColumn(left, 0);
            row.Children.Add(left);

            var chk = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
            var swStyle = TryFindResource("PillSwitch") as Style;
            if (swStyle != null) chk.Style = swStyle;

            bool syncing = false;
            Action sync = () => { syncing = true; chk.IsChecked = getter(); syncing = false; };
            sync();
            _syncActions.Add(sync);
            chk.Checked += (s, e) => { if (!syncing) { setter(true); _cfg.Save(_configPath); UpdateHeroProfileSummary(); } };
            chk.Unchecked += (s, e) => { if (!syncing) { setter(false); _cfg.Save(_configPath); UpdateHeroProfileSummary(); } };
            Grid.SetColumn(chk, 1);
            row.Children.Add(chk);
            wrap.Child = row;
            return wrap;
        }

        private void SyncAllControls()
        {
            foreach (var a in _syncActions) a();
            UpdateHeroProfileSummary();
        }

        private UIElement BuildPresetsPage()
        {
            StackPanel body;
            var sv = MakeSubPage("Performance Presets", "One-click hardware-tuned profiles. All 6 GB defaults keep >=720p base resolution and hold VRAM safely under 4.8 GB.", out body);

            var grid = new UniformGrid { Columns = 2 };
            grid.Children.Add(MakePresetCard("6gb_1610_smooth", "RECOMMENDED • 6 GB LAPTOP", "6 GB Laptop 16:10 Smooth (800p Base)",
                "1920x1200 borderless • Series S • DLSS Quality (1280x800 internal) • Auto Preset E (CNN, zero night RGB halos) • 0.4 RCAS Sharpen • 2x DLSS MFG • 1850 MB Stream / 4800 MB Cap • 1-Level Textures (zero 6 GB spill!) • 8x AF • 85% Crowd/Traffic"));
            grid.Children.Add(MakePresetCard("6gb_max_fps", "HIGHEST NATIVE FPS • 6 GB", "6 GB Max Native FPS (720p+ Base)",
                "1680x1050 borderless • Series S • DLSS Quality (~1120x700 internal) • Auto Preset E • 2x DLSS MFG • 1800 MB Stream • 1-Level Textures • 80% Draw Distance • 75% Crowd/Traffic • Lighter Shadows & Grass for 24–30+ native FPS in dense city"));
            grid.Children.Add(MakePresetCard("8gb_high", "8–12 GB GPUS", "8–12 GB High Visuals",
                "1920x1200 / 1080p • Series X console visuals • DLSS Quality • Auto Preset • 2x DLSS MFG • 3200 MB Stream • Full Textures • 256 MB Kept Mips • 100% Crowd & Traffic"));
            grid.Children.Add(MakePresetCard("16gb_ultra", "16+ GB / RTX 4080–5090", "16+ GB Ultra / 1600p–4K",
                "2560x1600 / 2560x1440 • Series X stock ultra • DLSS Preset K (Transformer) • 2x DLSS MFG • Unlimited Stream Budget • Full Hardware RT Fast Trace"));

            body.Children.Add(grid);
            HighlightPresetCard(_cfg.Preset);
            return sv;
        }

        private Border MakePresetCard(string id, string tag, string title, string desc)
        {
            var card = new Border
            {
                Background = B("#D0140F22"),
                BorderBrush = B("#32254C"),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(15),
                Padding = new Thickness(22, 20, 22, 20),
                Margin = new Thickness(0, 0, 14, 14),
                Cursor = Cursors.Hand
            };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = tag, Foreground = B("#FF4DA6"), FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 7) });
            sp.Children.Add(new TextBlock { Text = title, Foreground = Brushes.White, FontSize = 16.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 9) });
            sp.Children.Add(new TextBlock { Text = desc, Foreground = B("#B8B0CF"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, LineHeight = 19 });
            card.Child = sp;

            card.MouseLeftButtonUp += (s, e) =>
            {
                var hw = HardwareInfo.Current;
                bool is1610 = hw.ScreenWidth > 0 && hw.ScreenHeight > 0 && Math.Abs((double)hw.ScreenWidth / hw.ScreenHeight - 1.6) < 0.05;
                _cfg.ApplyPreset(id, is1610);
                _cfg.Save(_configPath);
                SyncAllControls();
                HighlightPresetCard(id);
                Toast("Applied preset: " + title);
            };
            _presetCards[id] = card;
            return card;
        }

        private void HighlightPresetCard(string activeId)
        {
            foreach (var kv in _presetCards)
            {
                bool on = kv.Key == activeId;
                kv.Value.BorderBrush = on ? B("#FF2E93") : B("#32254C");
                kv.Value.Background = on ? B("#E0231438") : B("#D0140F22");
                kv.Value.Effect = on ? new DropShadowEffect { Color = Color.FromRgb(255, 46, 147), BlurRadius = 18, ShadowDepth = 0, Opacity = 0.4 } : null;
            }
        }

        private UIElement BuildDisplayPage()
        {
            StackPanel body;
            var sv = MakeSubPage("Display, Upscaling & Frame Generation", "Configure native 16:10/16:9 output, DLSS / Intel XeSS 3.0.2 / AMD FSR upscaling, and DLSS MFG / XeSS FG / FSR FG.", out body);

            StackPanel c1;
            body.Children.Add(MakeCard("DISPLAY & OUTPUT", out c1));
            c1.Children.Add(MakeComboRow("Console Profile", "Series S saves ~1.2 GB VRAM and boosts native FPS on 6–8 GB GPUs; Series X unlocks full console fidelity.", new[] { "series-s", "series-x" }, () => _cfg.ConsoleProfile, v => _cfg.ConsoleProfile = v));
            c1.Children.Add(MakeComboRow("Output Resolution", "1920x1200 Quality renders at 1280x800 internal (>=720p base). 1680x1050 Quality renders at 1120x700.", new[] { "1920x1200", "1680x1050", "1280x800", "1920x1080", "2560x1600", "2560x1440", "3440x1440", "3840x2160", "3840x2400", "default" }, () => _cfg.Resolution, v => _cfg.Resolution = v));
            c1.Children.Add(MakeComboRow("Window Mode", "Borderless fills the monitor with Direct Flip & instant Alt+Tab (Alt+Enter toggles live).", new[] { "borderless", "windowed" }, () => _cfg.DisplayMode, v => _cfg.DisplayMode = v));
            c1.Children.Add(MakeToggleRow("16:10 / Ultrawide Aspect Patches", "Enables full-screen non-16:9 camera & UI scaling (required for 1920x1200, 1680x1050, 2560x1600, 3440x1440).", () => _cfg.UltrawidePatches, v => _cfg.UltrawidePatches = v));
            c1.Children.Add(MakeComboRow("Native FPS Cap", "Target frame rate for the game simulation (60 recommended; 30/40 for console-locked pacing).", new[] { "60", "40", "30", "20" }, () => _cfg.FrameRate, v => _cfg.FrameRate = v));
            c1.Children.Add(MakeToggleRow("Tear-Free Borderless", "Eliminates screen tearing in borderless fullscreen without adding full VSync latency.", () => _cfg.NoTearing, v => _cfg.NoTearing = v));
            c1.Children.Add(MakeToggleRow("Hardware VSync", "Locks presentation to monitor refresh rate (keep OFF if using Tear-Free or VRR/G-Sync).", () => _cfg.VSync, v => _cfg.VSync = v));
            c1.Children.Add(MakeComboRow("HDR10 Output", "Requires Windows HDR enabled on your monitor; falls back cleanly to SDR otherwise.", new[] { "off", "on" }, () => _cfg.Hdr, v => _cfg.Hdr = v));

            StackPanel c2;
            body.Children.Add(MakeCard("SUPER RESOLUTION UPSCALING", out c2));
            c2.Children.Add(MakeComboRow("Upscaler Backend", "DLSS (NVIDIA), Intel XeSS 3.0.2 (any GPU, great stability), AMD FSR 3.1/4, or Game Default (off).", new[] { "dlss", "xess", "fsr", "off" }, () => _cfg.Upscaler, v => _cfg.Upscaler = v));
            c2.Children.Add(MakeComboRow("Upscaler Quality Mode", "Quality (67%, 1280x800 on 1920x1200) or Balanced (58%) keeps internal base crisp >=720p.", new[] { "native", "ultra quality", "quality", "balanced", "performance", "ultra performance" }, () => _cfg.UpscalerMode, v => _cfg.UpscalerMode = v));
            c2.Children.Add(MakeComboRow("DLSS Model Preset", "auto = CNN Preset E on RTX 20/30 (+2–3 ms GPU FPS & zero night RGB outlines), Transformer K on RTX 40/50.", new[] { "auto", "E", "K", "M", "J" }, () => _cfg.DlssPreset, v => _cfg.DlssPreset = v));
            c2.Children.Add(MakeComboRow("DLSS-INT8 SM86 Runtime", "Natively unlocks 2x/3x/4x DLSS MFG on RTX 30 series with zero overlay popup (auto-int8 recommended).", new[] { "auto-int8", "auto-perf", "m-int8", "l-int8", "off" }, () => _cfg.DlssInt8, v => _cfg.DlssInt8 = v));
            c2.Children.Add(MakeComboRow("Upscaler Sharpening", "0.4 recommended with DLSS Preset E for crisp detail without haloing.", new[] { "off", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1" }, () => _cfg.Sharpening, v => _cfg.Sharpening = v));
            c2.Children.Add(MakeComboRow("DLSS Sharpener Filter", "AMD RCAS (anti-ringing + denoise) or AMD CAS (micro-contrast).", new[] { "rcas", "cas" }, () => _cfg.Sharpener, v => _cfg.Sharpener = v));
            c2.Children.Add(MakeComboRow("DLSS Ray Reconstruction", "Denoises RT reflections/shadows via nvngx_dlssd.dll (~300 MB extra VRAM; best on 8+ GB GPUs).", new[] { "off", "on" }, () => _cfg.RayReconstruction, v => _cfg.RayReconstruction = v));

            StackPanel c3;
            body.Children.Add(MakeCard("FRAME GENERATION & LOW LATENCY", out c3));
            c3.Children.Add(MakeComboRow("Frame Generator Backend", "dlss = NVIDIA DLSS MFG (2x/3x/4x on RTX 30 via DLSS-INT8); xess = Intel XeSS 3.0.2 FG + XeLL (2x on NVIDIA/AMD, up to 4x on Arc; set here or click Restart in F10); fsr = AMD FSR FG (2x).", new[] { "dlss", "xess", "fsr", "off" }, () => _cfg.FrameGenerator, v => _cfg.FrameGenerator = v));
            c3.Children.Add(MakeComboRow("Frame Generation Multiplier", "2x gives cleanest image & lowest latency; 3x/4x enables Multi-Frame Gen with DLSS MFG.", new[] { "off", "2x", "3x", "4x" }, () => _cfg.FrameGeneration, v => _cfg.FrameGeneration = v));
            c3.Children.Add(MakeComboRow("Frame Gen Output FPS Cap", "Optional cap on presented FG output (e.g. 40 or 48) for steady pacing & lower input lag.", new[] { "off", "30", "36", "40", "48", "60", "72" }, () => _cfg.FgFpsCap, v => _cfg.FgFpsCap = v));
            c3.Children.Add(MakeComboRow("NVIDIA Reflex", "boost holds highest GPU clocks and slashes input latency with Frame Gen.", new[] { "boost", "on", "off" }, () => _cfg.Reflex, v => _cfg.Reflex = v));
            c3.Children.Add(MakeComboRow("Reflex 2 Frame Warp (Experimental)", "Reprojects HUDless 3D frame to latest aim before display (best in 1st-person without FG).", new[] { "off", "on" }, () => _cfg.FrameWarp, v => _cfg.FrameWarp = v));

            StackPanel c4;
            body.Children.Add(MakeCard("CAMERA & IN-GAME HUD", out c4));
            c4.Children.Add(MakeComboRow("First-Person View at Start", "Also toggleable anytime live in-game with F7 or F10 -> Picture.", new[] { "off", "on" }, () => _cfg.FirstPerson, v => _cfg.FirstPerson = v));
            c4.Children.Add(MakeComboRow("First-Person FOV", "Horizontal FOV in degrees when First-Person View is active ('game' uses stock FOV).", new[] { "game", "75", "80", "85", "90", "95", "100", "105", "110", "120" }, () => _cfg.FirstPersonFov, v => _cfg.FirstPersonFov = v));
            c4.Children.Add(MakeToggleRow("Show F9 Performance HUD at Launch", "F9 cycles SHADDER v10 HUD: Off -> Compact -> Expanded -> Off.", () => _cfg.PerfOverlayOnStart, v => _cfg.PerfOverlayOnStart = v));
            c4.Children.Add(MakeComboRow("F9 / F10 Overlay Scale", "Adjusts in-game HUD size.", new[] { "75%", "100%", "125%", "150%", "200%" }, () => _cfg.PanelScale, v => _cfg.PanelScale = v));
            c4.Children.Add(MakeToggleRow("Hide Top Pipeline Compilation Banner", "Hides the top magenta pipeline bar during shader compilation.", () => _cfg.HidePipelineBanner, v => _cfg.HidePipelineBanner = v));

            return sv;
        }

        private UIElement BuildTexturesPage()
        {
            StackPanel body;
            var sv = MakeSubPage("Textures, VRAM & Ray-Tracing Memory", "Balanced 6 GB streaming prevents shared-RAM PCIe thrashing and keeps textures consistently sharp.", out body);

            StackPanel c1;
            body.Children.Add(MakeCard("STREAMING & VRAM BUDGETS", out c1));
            c1.Children.Add(MakeComboRow("Stream Budget (MB)", "1850 MB keeps 6 GB GPUs safely inside local VRAM without triggering emergency level-2 blur.", new[] { "1850", "1800", "2000", "2200", "2600", "3200", "4000", "default" }, () => _cfg.StreamBudgetMb, v => _cfg.StreamBudgetMb = v));
            c1.Children.Add(MakeComboRow("Card Budget Cap (MB)", "4800 MB gives 200 MB headroom below Windows DXGI's 5.0 GB ceiling to stop PCIe stutters.", new[] { "4800", "4700", "5000", "5200", "default" }, () => _cfg.CardBudgetMb, v => _cfg.CardBudgetMb = v));
            c1.Children.Add(MakeComboRow("Texture Detail", "1 level down saves ~600 MB VRAM on 6 GB cards — prevents overflow to blurry emergency level-2!", new[] { "full", "1 level down", "2 levels down" }, () => _cfg.TextureDetail, v => _cfg.TextureDetail = v));
            c1.Children.Add(MakeComboRow("Kept Mips Cache (MB)", "Caps retained unreferenced mip levels in VRAM (128 MB recommended on 6 GB cards).", new[] { "128", "256", "512", "default" }, () => _cfg.KeptMipsMb, v => _cfg.KeptMipsMb = v));
            c1.Children.Add(MakeComboRow("Streamed Arena Keep (MB)", "Keeps committed staging pages warm in RAM to avoid VirtualAlloc hitches while driving.", new[] { "256", "128", "64", "0" }, () => _cfg.ArenaKeepMb, v => _cfg.ArenaKeepMb = v));
            c1.Children.Add(MakeComboRow("Anisotropic Filtering Floor", "8x keeps roads crisp while avoiding sub-pixel asphalt shimmering dots at 700–800p internal.", new[] { "8", "16", "4", "1" }, () => _cfg.Anisotropy, v => _cfg.Anisotropy = v));
            c1.Children.Add(MakeComboRow("Texture Mip Bias", "auto matches active upscaler scale; negative values sharpen further.", new[] { "auto", "-1.0", "-0.5", "0.0", "0.5" }, () => _cfg.MipBias, v => _cfg.MipBias = v));
            c1.Children.Add(MakeComboRow("DirectStorage RAM Cache (GB)", "Caps DirectStorage decompression cache in system RAM (leave default for 16 GB RAM).", new[] { "default", "1", "2", "4" }, () => _cfg.DStorageCacheGb, v => _cfg.DStorageCacheGb = v));

            StackPanel c2;
            body.Children.Add(MakeCard("ADAPTIVE RAY-TRACING VRAM OPTIMIZER", out c2));
            c2.Children.Add(MakeComboRow("RT Minimize Memory Flag", "Compacts BLAS acceleration structures by ~20–30% on <9 GB cards.", new[] { "on", "auto", "off" }, () => _cfg.RtMinimizeMemory, v => _cfg.RtMinimizeMemory = v));
            c2.Children.Add(MakeComboRow("RT Positions Pool (MB)", "Sparse RT vertex pool (256 MB recommended for 6 GB cards; 512 MB for 12+ GB).", new[] { "256", "192", "384", "512" }, () => _cfg.RtPositionsMb, v => _cfg.RtPositionsMb = v));
            c2.Children.Add(MakeComboRow("RT Fast Trace Mode", "off saves VRAM on 6–8 GB cards; all prioritizes trace speed on 12+ GB cards.", new[] { "off", "auto", "all" }, () => _cfg.RtFastTrace, v => _cfg.RtFastTrace = v));

            return sv;
        }

        private UIElement BuildLightingPage()
        {
            StackPanel body;
            var sv = MakeSubPage("Lighting, Visuals & Stability Fixes", "Fine-tune world density, shadows, screen effects, and SHADDER v10's visual bug fixes.", out body);

            StackPanel c1;
            body.Children.Add(MakeCard("WORLD DETAIL & DENSITY", out c1));
            c1.Children.Add(MakeComboRow("Lighting & Shadow Profile", "balanced_console keeps rich lighting while trimming expensive RT local shadows & grass; max_fps pushes highest native FPS.", new[] { "balanced_console", "max_fps", "stock" }, () => _cfg.VisualProfile, v => _cfg.VisualProfile = v));
            c1.Children.Add(MakeComboRow("Draw Distance Scale", "Scales object & grass LOD distance live to cut CPU draw calls in dense city zones.", new[] { "100%", "90%", "80%", "70%", "60%", "50%", "125%" }, () => _cfg.DrawScale, v => _cfg.DrawScale = v));
            c1.Children.Add(MakeComboRow("Pedestrian Crowd Density", "Scales ambient pedestrian spawns live (85% or 75% boosts dense city 1% lows).", new[] { "100%", "85%", "75%", "65%", "50%", "125%" }, () => _cfg.CrowdDensity, v => _cfg.CrowdDensity = v));
            c1.Children.Add(MakeComboRow("Vehicle Traffic Density", "Scales road & parked vehicle spawns live.", new[] { "100%", "85%", "75%", "65%", "50%", "125%" }, () => _cfg.TrafficDensity, v => _cfg.TrafficDensity = v));

            StackPanel c2;
            body.Children.Add(MakeCard("SHADDER v10 VISUAL FIXES", out c2));
            c2.Children.Add(MakeToggleRow("Unfused FMA Shadow Fix (NVIDIA 16x16 Blocks)", "Splits fused v_fma_f32 in DXIL to eliminate 16x16 dark shadow squares & X-crosses on NVIDIA GPUs.", () => _cfg.FmaSplit, v => _cfg.FmaSplit = v));
            c2.Children.Add(MakeToggleRow("Backlit Hair Glow Fix (Low RT Shadows)", "Prevents hair from glowing against sunlight when rt_local_shadows is set to low.", () => _cfg.HairTileShadows, v => _cfg.HairTileShadows = v));
            c2.Children.Add(MakeToggleRow("Dynamic Weather & Cloud Fix", "Fixes stuck or broken dynamic weather transitions.", () => _cfg.WeatherFix, v => _cfg.WeatherFix = v));

            StackPanel c3;
            body.Children.Add(MakeCard("POST-PROCESSING & LANGUAGE", out c3));
            c3.Children.Add(MakeComboRow("Motion Blur", "off recommended for sharper driving & cleaner Frame Generation.", new[] { "off", "on" }, () => _cfg.MotionBlur, v => _cfg.MotionBlur = v));
            c3.Children.Add(MakeComboRow("Depth of Field", "Screen-space cinematic blur.", new[] { "on", "off" }, () => _cfg.DepthOfField, v => _cfg.DepthOfField = v));
            c3.Children.Add(MakeComboRow("Vignette", "Darkens screen corners.", new[] { "on", "off" }, () => _cfg.Vignette, v => _cfg.Vignette = v));
            c3.Children.Add(MakeComboRow("Aim & Speed Vignette", "Darker vignette while aiming or driving fast.", new[] { "on", "off" }, () => _cfg.AimVignette, v => _cfg.AimVignette = v));
            c3.Children.Add(MakeComboRow("Dark Screen Edges", "Edge gradient in final composite.", new[] { "on", "off" }, () => _cfg.DarkEdges, v => _cfg.DarkEdges = v));
            c3.Children.Add(MakeComboRow("Heat Haze Shimmer", "Atmospheric heat shimmer distortion.", new[] { "on", "off" }, () => _cfg.HeatHaze, v => _cfg.HeatHaze = v));
            c3.Children.Add(MakeComboRow("Game Language", "Overrides in-game language (auto follows Windows).", new[] { "auto", "en-US", "fr-FR", "de-DE", "es-ES", "es-MX", "pt-BR", "it-IT", "ru-RU", "pl-PL", "ko-KR", "zh-CN", "zh-TW" }, () => _cfg.GameLanguage, v => _cfg.GameLanguage = v));

            return sv;
        }

        private UIElement BuildEngineModsPage()
        {
            StackPanel body;
            var sv = MakeSubPage("Engine, Entitlements & WorldSmith Mod Menu", "Unlock built-in edition bonuses, toggle WorldSmith Trainer VI cleanly (0% overhead when OFF), and verify runtime packs.", out body);

            StackPanel c1;
            body.Children.Add(MakeCard("DLC & EDITION ENTITLEMENTS (ZERO FPS COST)", out c1));
            c1.Children.Add(MakeToggleRow("Unlock Ultimate Edition Content (9PN4LLBR8RCH)", "Answers the game's built-in store check for Ultimate Edition outfits, vehicles & bonuses.", () => _cfg.UltimateEdition, v => _cfg.UltimateEdition = v));
            c1.Children.Add(MakeToggleRow("Unlock Vice City Pack (9PLVSSH8849X)", "Answers the game's built-in store check for the Vice City bonus pack.", () => _cfg.ViceCityPack, v => _cfg.ViceCityPack = v));

            StackPanel c2;
            body.Children.Add(MakeCard("WORLDSMITH TRAINER VI — MOD MENU", out c2));
            c2.Children.Add(MakeToggleRow("Enable WorldSmith Trainer VI Mod Menu", "When ON, loads engine\\mods\\worldsmith.dll (press F8 in-game to open). When OFF, the DLL is not loaded — 0% FPS/RAM/VRAM impact.", () => _cfg.EnableWorldSmith, v => { _cfg.EnableWorldSmith = v; SyncWorldSmithDll(); RefreshHealthPanel(); }));
            var modBtnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 4) };
            modBtnRow.Children.Add(MakeIconGlassButton(ICO_FOLDER, false, "Open Mods Folder", 176, 38, () => OpenFolder(System.IO.Path.Combine(_engineDir, "mods"))));
            c2.Children.Add(modBtnRow);

            StackPanel c3;
            body.Children.Add(MakeCard("CPU, PIPELINES & CONTROLLER", out c3));
            c3.Children.Add(MakeComboRow("Subrender Worker Threads", "auto picks optimal thread count (6–8) for longest-first parallel draw recording.", new[] { "auto", "5", "6", "7", "8" }, () => _cfg.SubrenderWorkers, v => _cfg.SubrenderWorkers = v));
            c3.Children.Add(MakeToggleRow("Skip Intro Logos (-skipToIIS)", "Jumps straight into the main menu / loading screen.", () => _cfg.SkipIntro, v => _cfg.SkipIntro = v));
            c3.Children.Add(MakeToggleRow("Async Compute Queue", "Overlaps compute shaders with graphics rendering (recommended ON).", () => _cfg.AsyncCompute, v => _cfg.AsyncCompute = v));
            c3.Children.Add(MakeToggleRow("Lazy Pipeline Compilation", "Defers unused pipelines until drawn (keep OFF after first warm-up for hitch-free driving).", () => _cfg.LazyPipelines, v => _cfg.LazyPipelines = v));
            c3.Children.Add(MakeToggleRow("Parachute Mission Crash Guard", "Prevents mission soft-locks during parachute sequences.", () => _cfg.ParachuteGuard, v => _cfg.ParachuteGuard = v));
            c3.Children.Add(MakeToggleRow("Auto-Minimize Launcher While Playing", "Minimizes SHADDER v10 during gameplay so it uses ~0% CPU/GPU.", () => _cfg.AutoMinimize, v => _cfg.AutoMinimize = v));
            c3.Children.Add(MakeToggleRow("Above-Normal Process Priority", "Prioritizes the game without starving Windows audio threads.", () => _cfg.AboveNormalPriority, v => _cfg.AboveNormalPriority = v));
            c3.Children.Add(MakeToggleRow("GPU Crash Diagnostics (DRED)", "Enables D3D12 DRED breadcrumbs for crash logs (slight overhead; use only when debugging).", () => _cfg.GpuCrashDiagnostics, v => _cfg.GpuCrashDiagnostics = v));
            c3.Children.Add(MakeComboRow("DualSense / PlayStation Input", "auto detects native HID or SDL3; native enables full PS5 adaptive triggers & haptics.", new[] { "auto", "native", "sdl" }, () => _cfg.DsInput, v => _cfg.DsInput = v));
            c3.Children.Add(MakeComboRow("DualSense Trigger Strength", "Adaptive trigger resistance level on PS5 DualSense controllers.", new[] { "strong", "medium", "weak", "off" }, () => _cfg.DsTriggerStrength, v => _cfg.DsTriggerStrength = v));

            var swGrid = new Grid { Margin = new Thickness(0, 12, 0, 6) };
            swGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            swGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
            var swLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            swLeft.Children.Add(new TextBlock { Text = "Extra Engine Switches (Optional)", Foreground = Brushes.White, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
            swLeft.Children.Add(new TextBlock { Text = "Space-separated KEY=VAL overrides passed directly to the runtime.", Foreground = B("#9B91B8"), FontSize = 11.8, Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(swLeft, 0);
            swGrid.Children.Add(swLeft);
            var swBox = new TextBox
            {
                Height = 36,
                Background = B("#1C152E"),
                Foreground = Brushes.White,
                BorderBrush = B("#3F2E60"),
                Padding = new Thickness(10, 7, 10, 7),
                FontSize = 12.5,
                Text = _cfg.ExtraSwitches
            };
            swBox.TextChanged += (s, e) => { _cfg.ExtraSwitches = swBox.Text; _cfg.Save(_configPath); };
            Grid.SetColumn(swBox, 1);
            swGrid.Children.Add(swBox);
            c3.Children.Add(swGrid);

            StackPanel c4;
            body.Children.Add(MakeCard("RUNTIME PACK HEALTH CHECK", out c4));
            _healthPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            c4.Children.Add(_healthPanel);
            RefreshHealthPanel();

            return sv;
        }

        private void RefreshHealthPanel()
        {
            if (_healthPanel == null) return;
            _healthPanel.Children.Clear();
            var checks = new[]
            {
                Tuple.Create("SHADDER v10 Engine", File.Exists(_engineExe)),
                Tuple.Create("Agility SDK " + HardwareInfo.Current.AgilityVersion, File.Exists(System.IO.Path.Combine(_engineDir, "D3D12", "D3D12Core.dll"))),
                Tuple.Create("Shaders (" + (Directory.Exists(System.IO.Path.Combine(_engineDir, "shader-replace")) ? Directory.GetFiles(System.IO.Path.Combine(_engineDir, "shader-replace"), "*.dxil", SearchOption.AllDirectories).Length : 0) + " DXIL)", Directory.Exists(System.IO.Path.Combine(_engineDir, "shader-replace"))),
                Tuple.Create("NVIDIA DLSS SR/RR", File.Exists(System.IO.Path.Combine(_engineDir, "dlss", "nvngx_dlss.dll"))),
                Tuple.Create("DLSS-INT8 (SM86 MFG)", File.Exists(System.IO.Path.Combine(_engineDir, "dlss-int8", "dlssg_sm86.dll"))),
                Tuple.Create("NVIDIA Streamline", File.Exists(System.IO.Path.Combine(_engineDir, "streamline", "sl.interposer.dll"))),
                Tuple.Create("Intel XeSS 3.0.2 SR+FG+XeLL", File.Exists(System.IO.Path.Combine(_engineDir, "xess", "libxess.dll")) && File.Exists(System.IO.Path.Combine(_engineDir, "xess", "libxess_fg.dll")) && File.Exists(System.IO.Path.Combine(_engineDir, "xess", "libxell.dll"))),
                Tuple.Create("AMD FSR 3.1/4 SR+FG", File.Exists(System.IO.Path.Combine(_engineDir, "fsr", "amd_fidelityfx_loader_dx12.dll"))),
                Tuple.Create("WorldSmith Mod (" + (_cfg.EnableWorldSmith ? "ACTIVE" : "Standby") + ")", File.Exists(System.IO.Path.Combine(_engineDir, "mods-optional", "worldsmith.dll")))
            };
            foreach (var c in checks)
            {
                var pill = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(12, 7, 12, 7),
                    Margin = new Thickness(0, 0, 8, 8),
                    Background = c.Item2 ? B("#281D3D2E") : B("#33421824"),
                    BorderBrush = c.Item2 ? B("#664ADE80") : B("#88F87171"),
                    BorderThickness = new Thickness(1)
                };
                pill.Child = new TextBlock
                {
                    Text = (c.Item2 ? "\u2713  " : "\u2717  ") + c.Item1,
                    Foreground = c.Item2 ? B("#BBF7D0") : B("#FECACA"),
                    FontSize = 12,
                    FontWeight = FontWeights.Medium
                };
                _healthPanel.Children.Add(pill);
            }
        }

        private UIElement BuildTelemetryPage()
        {
            StackPanel body;
            var sv = MakeSubPage("Session Telemetry & History", "Track native FPS, 95th-percentile frame pacing, peak VRAM, and play duration across every SHADDER v10 session.", out body);

            var kpi = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 18) };
            kpi.Children.Add(MakeKpiCard("LATEST AVG FPS", "--", "#4ADE80", out _telAvgFps));
            kpi.Children.Add(MakeKpiCard("P95 FRAME TIME", "--", "#38BDF8", out _telP95Ms));
            kpi.Children.Add(MakeKpiCard("PEAK VRAM", "--", "#F472B6", out _telPeakVram));
            kpi.Children.Add(MakeKpiCard("LAST DURATION", "--", "#FBBF24", out _telDuration));
            body.Children.Add(kpi);

            StackPanel c1;
            body.Children.Add(MakeCard("LATEST SESSION DETAILS", out c1));
            _telRawSummary = new TextBlock
            {
                Text = "No SHADDER v10 play sessions recorded yet.",
                Foreground = B("#DED7F5"),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12.2,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 14)
            };
            c1.Children.Add(_telRawSummary);
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            btnRow.Children.Add(MakeGlassButton("Refresh Telemetry", 156, 36, () => { RefreshTelemetryUI(); Toast("Telemetry refreshed."); }));
            var openLog = MakeGlassButton("Open Latest Log", 150, 36, OpenLatestLog);
            openLog.Margin = new Thickness(10, 0, 0, 0);
            btnRow.Children.Add(openLog);
            var clrHist = MakeGlassButton("Clear History", 132, 36, () =>
            {
                string hist = System.IO.Path.Combine(_cfg.LogDir, "sessions.tsv");
                if (File.Exists(hist)) File.Delete(hist);
                RefreshTelemetryUI();
                Toast("Session history cleared.");
            });
            clrHist.Margin = new Thickness(10, 0, 0, 0);
            btnRow.Children.Add(clrHist);
            c1.Children.Add(btnRow);

            StackPanel c2;
            body.Children.Add(MakeCard("SESSION HISTORY", out c2));
            _sessionHistoryHost = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            c2.Children.Add(_sessionHistoryHost);

            return sv;
        }

        private Border MakeKpiCard(string label, string val, string accent, out TextBlock valueBlock)
        {
            var b = new Border
            {
                Background = B("#D4140F22"),
                BorderBrush = B("#32254C"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(18, 16, 18, 16),
                Margin = new Thickness(0, 0, 12, 0)
            };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label, Foreground = B("#9B91B8"), FontSize = 10.5, FontWeight = FontWeights.Bold });
            valueBlock = new TextBlock { Text = val, Foreground = B(accent), FontSize = 23, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 5, 0, 0) };
            sp.Children.Add(valueBlock);
            b.Child = sp;
            return b;
        }

        private UIElement BuildToolsPage()
        {
            StackPanel body;
            var sv = MakeSubPage("Tools, Saves & Paths", "All saves, shader caches, logs, and engine files stay cleanly self-contained inside this SHADDER v10 folder.", out body);

            StackPanel c1;
            body.Children.Add(MakeCard("PATHS", out c1));
            c1.Children.Add(MakePathRow("Game Executable (game_scarlett_master.exe)", () => _cfg.GameExe, v => _cfg.GameExe = v, true));
            c1.Children.Add(MakePathRow("Local Saves & Settings Folder (data)", () => _cfg.DataDir, v => _cfg.DataDir = v, false));
            c1.Children.Add(MakePathRow("Shader & Pipeline Cache Folder", () => _cfg.CacheDir, v => _cfg.CacheDir = v, false));
            c1.Children.Add(MakePathRow("Logs Folder", () => _cfg.LogDir, v => _cfg.LogDir = v, false));

            StackPanel c2;
            body.Children.Add(MakeCard("SHADER PRE-WARM & DRIVER OPTIMIZATIONS", out c2));
            var g1 = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 6) };
            g1.Children.Add(MakeActionTile(ICO_SPARK, "#FF2E93", "Pre-Warm Shaders (Fast)", "Translates game shaders ahead of launch with live progress screen", () => RunShaderPrep(false)));
            g1.Children.Add(MakeActionTile(ICO_LAYERS, "#FF4DA6", "Pre-Warm Shaders + Pipelines", "Builds shaders & graphics pipelines to eliminate first-run hitches", () => RunShaderPrep(true)));
            g1.Children.Add(MakeActionTile(ICO_CPU, "#4ADE80", "Apply NVIDIA 1 GB Shader Heap", "One-time NVIDIA driver profile fix for smoother pipeline caching", ApplyNvidiaShaderHeap));
            g1.Children.Add(MakeActionTile(ICO_DISPLAY, "#38BDF8", "Pin High-Performance GPU", "Locks SHADDER v10 & GTA VI to your discrete GPU in Windows", () => { EnsureHighPerformanceGpuPreference(); Toast("Pinned SHADDER v10 & GTA VI to High-Performance GPU."); }));
            c2.Children.Add(g1);

            StackPanel c3;
            body.Children.Add(MakeCard("FOLDERS & SAVE TOOLS", out c3));
            var g2 = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 6) };
            g2.Children.Add(MakeActionTile(ICO_FOLDER, "#C084FC", "Open Local Saves Folder", "Browse local data\\ saves folder", () => OpenFolder(_cfg.DataDir)));
            g2.Children.Add(MakeActionTile(ICO_FOLDER, "#F472B6", "Open Shader Cache Folder", "Browse local cache\\ shader & DirectStorage folder", () => OpenFolder(_cfg.CacheDir)));
            g2.Children.Add(MakeActionTile(ICO_FOLDER, "#FBBF24", "Open Logs & Telemetry Folder", "Browse local logs\\ & session history", () => OpenFolder(_cfg.LogDir)));
            g2.Children.Add(MakeActionTile(ICO_FOLDER, "#60A5FA", "Import Existing Saves Folder...", "One-way copy of saves from any previous install into SHADDER v10", ImportSavesFromFolder));
            c3.Children.Add(g2);

            return sv;
        }

        private Border MakeActionTile(string iconData, string accentHex, string title, string subtitle, Action onClick)
        {
            var card = new Border
            {
                Background = B("#CC1A132B"),
                BorderBrush = B("#382A54"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 14, 16, 14),
                Margin = new Thickness(0, 0, 12, 12),
                Cursor = Cursors.Hand
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var iconBadge = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(10),
                Background = B("#26FFFFFF"),
                Margin = new Thickness(0, 0, 14, 0),
                Child = VecIcon(iconData, accentHex, 18, 1.7)
            };
            sp.Children.Add(iconBadge);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = title, Foreground = Brushes.White, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
            text.Children.Add(new TextBlock { Text = subtitle, Foreground = B("#9B91B8"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            sp.Children.Add(text);
            card.Child = sp;

            card.MouseEnter += (s, e) => { card.BorderBrush = B("#FF2E93"); card.Background = B("#E624193B"); };
            card.MouseLeave += (s, e) => { card.BorderBrush = B("#382A54"); card.Background = B("#CC1A132B"); };
            card.MouseLeftButtonUp += (s, e) => onClick();
            return card;
        }

        private Grid MakePathRow(string label, Func<string> getter, Action<string> setter, bool isFile)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var lbl = new TextBlock { Text = label, Foreground = B("#D0C8E6"), FontSize = 12.5, FontWeight = FontWeights.Medium, Margin = new Thickness(0, 0, 0, 6) };
            Grid.SetRow(lbl, 0);
            Grid.SetColumnSpan(lbl, 2);
            g.Children.Add(lbl);

            var tb = new TextBox
            {
                Height = 36,
                Background = B("#1C152E"),
                Foreground = Brushes.White,
                BorderBrush = B("#3F2E60"),
                Padding = new Thickness(11, 7, 11, 7),
                FontSize = 12.5,
                Text = getter()
            };
            _syncActions.Add(() => tb.Text = getter());
            tb.TextChanged += (s, e) => { setter(tb.Text.Trim()); _cfg.Save(_configPath); };
            Grid.SetRow(tb, 1);
            Grid.SetColumn(tb, 0);
            g.Children.Add(tb);

            var btn = MakeGlassButton("Browse...", 104, 36, () =>
            {
                if (isFile)
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog
                    {
                        Title = "Select game_scarlett_master.exe",
                        Filter = "GTA VI Executable (game_scarlett_master.exe)|game_scarlett_master.exe|All Executables (*.exe)|*.exe"
                    };
                    if (dlg.ShowDialog() == true) { tb.Text = dlg.FileName; setter(dlg.FileName); _cfg.Save(_configPath); }
                }
                else
                {
                    using (var dlg = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = getter() })
                    {
                        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                        {
                            tb.Text = dlg.SelectedPath;
                            setter(dlg.SelectedPath);
                            _cfg.Save(_configPath);
                        }
                    }
                }
            });
            btn.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetRow(btn, 1);
            Grid.SetColumn(btn, 1);
            g.Children.Add(btn);
            return g;
        }

        private void UpdateHeroProfileSummary()
        {
            if (_heroProfileBadge == null) return;
            string up = _cfg.Upscaler.ToUpperInvariant() + " " + _cfg.UpscalerMode;
            if (_cfg.Upscaler == "dlss") up += " (" + (_cfg.DlssPreset == "auto" ? "Preset E" : "Preset " + _cfg.DlssPreset) + ")";
            string fg = (_cfg.FrameGeneration == "off" || _cfg.FrameGenerator == "off")
                ? "FG Off"
                : (_cfg.FrameGeneration + " " + _cfg.FrameGenerator.ToUpperInvariant() + " FG");
            string extras = "";
            if (_cfg.UltimateEdition) extras += "  \u2022  Ultimate";
            if (_cfg.EnableWorldSmith) extras += "  \u2022  WorldSmith F8";
            _heroProfileBadge.Text = _cfg.Resolution + "  \u2022  " + up + "  \u2022  " + fg + extras;
        }

        private void SyncWorldSmithDll()
        {
            try
            {
                string optDll = System.IO.Path.Combine(_engineDir, "mods-optional", "worldsmith.dll");
                string modsDir = System.IO.Path.Combine(_engineDir, "mods");
                string dstDll = System.IO.Path.Combine(modsDir, "worldsmith.dll");
                Directory.CreateDirectory(modsDir);
                if (_cfg.EnableWorldSmith)
                {
                    if (File.Exists(optDll)) File.Copy(optDll, dstDll, true);
                }
                else
                {
                    if (File.Exists(dstDll)) File.Delete(dstDll);
                }
            }
            catch { }
        }

        private void SyncSettingsIni()
        {
            try
            {
                string titleDir = System.IO.Path.Combine(_cfg.DataDir, "7952987A");
                Directory.CreateDirectory(titleDir);
                string iniPath = System.IO.Path.Combine(titleDir, "settings.ini");

                var pic = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "display_mode", _cfg.DisplayMode },
                    { "hdr", _cfg.Hdr },
                    { "frame_rate", _cfg.FrameRate },
                    { "upscaler", _cfg.Upscaler },
                    { "upscaler_mode", _cfg.UpscalerMode },
                    { "upscaler_sharpening", _cfg.Sharpening },
                    { "upscaler_sharpener", _cfg.Sharpener },
                    { "ray_reconstruction", _cfg.RayReconstruction },
                    { "frame_generation", _cfg.FrameGenerator == "off" ? "off" : _cfg.FrameGeneration },
                    { "frame_generator", _cfg.FrameGenerator == "off" ? "dlss" : _cfg.FrameGenerator },
                    { "reflex", _cfg.Reflex },
                    { "frame_warp", _cfg.FrameWarp },
                    { "texture_detail", _cfg.TextureDetail },
                    { "first_person", _cfg.FirstPerson },
                    { "depth_of_field", _cfg.DepthOfField },
                    { "vignette", _cfg.Vignette },
                    { "aim_vignette", _cfg.AimVignette },
                    { "dark_edges", _cfg.DarkEdges },
                    { "heat_haze", _cfg.HeatHaze },
                    { "draw_scale", _cfg.DrawScale },
                    { "crowd_density", _cfg.CrowdDensity == "90%" ? "85%" : _cfg.CrowdDensity },
                    { "traffic_density", _cfg.TrafficDensity == "90%" ? "85%" : _cfg.TrafficDensity },
                    { "motion_blur", _cfg.MotionBlur },
                    { "panel_scale", _cfg.PanelScale }
                };
                if (_cfg.FirstPersonFov != "game") pic["first_person_fov"] = _cfg.FirstPersonFov;

                var unt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (_cfg.VisualProfile == "balanced_console")
                {
                    unt["bvh_quality"] = "low";
                    unt["rt_local_shadows"] = "low";
                    unt["grass_lod"] = "0.75";
                    unt["small_cull_threshold"] = "1";
                    unt["shadow_grass_shadows"] = "low";
                    unt["shadow_particle_shadows"] = "off";
                    unt["tree_tessellation_enabled"] = "off";
                    unt["water_tessellation_quality"] = "low";
                    unt["volumetrics_lighting_quality"] = "low";
                    unt["volumetrics_raymarch_resolution_unclamped"] = "off";
                    unt["deepsurface_quality"] = "low";
                    unt["fur_display_quality"] = "low";
                    unt["hair_gpu_memory_budget"] = "low";
                }
                else if (_cfg.VisualProfile == "max_fps")
                {
                    unt["bvh_quality"] = "low";
                    unt["rt_local_shadows"] = "low";
                    unt["rt_directional_shadows"] = "low";
                    unt["rt_lod_light_shadows"] = "off";
                    unt["rt_dynamic_shadows"] = "off";
                    unt["grass_lod"] = "0.5";
                    unt["small_cull_threshold"] = "2";
                    unt["shadow_grass_shadows"] = "low";
                    unt["shadow_particle_shadows"] = "off";
                    unt["shadow_long_shadows"] = "off";
                    unt["tree_tessellation_enabled"] = "off";
                    unt["water_tessellation_quality"] = "low";
                    unt["water_simulation_quality"] = "low";
                    unt["volumetrics_quality"] = "low";
                    unt["volumetrics_lighting_quality"] = "low";
                    unt["volumetrics_raymarch_resolution_unclamped"] = "off";
                    unt["deepsurface_quality"] = "low";
                    unt["fur_display_quality"] = "low";
                    unt["hair_gpu_memory_budget"] = "low";
                    unt["hair_simulation_quality"] = "low";
                    unt["pom_quality"] = "low";
                }

                var sb = new StringBuilder();
                sb.AppendLine("# SHADDER v10 In-Game Settings (live-editable in F10)");
                sb.AppendLine("[picture]");
                foreach (var kv in pic) sb.Append(kv.Key).Append(" = ").AppendLine(kv.Value);
                if (unt.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("[untested]");
                    foreach (var kv in unt) sb.Append(kv.Key).Append(" = ").AppendLine(kv.Value);
                }
                File.WriteAllText(iniPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private void EnsureMfgUnlockerSilent()
        {
            try
            {
                string ini = System.IO.Path.Combine(_engineDir, "MFGUnlocker_ui.ini");
                if (!File.Exists(ini))
                    File.WriteAllText(ini, "hasSeenMenu=true\r\n", new UTF8Encoding(false));
            }
            catch { }
        }

        private void ApplyNvidiaShaderHeap()
        {
            if (!File.Exists(_engineExe)) return;
            try
            {
                var p = Process.Start(new ProcessStartInfo
                {
                    FileName = _engineExe,
                    Arguments = "nvprofile",
                    WorkingDirectory = _engineDir,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                if (p != null)
                {
                    p.WaitForExit(15000);
                    if (p.ExitCode == 0) Toast("NVIDIA 1 GB Shader Heap applied to SHADDER v10!");
                    else if (p.ExitCode == 3) Toast("NVIDIA Shader Heap already configured.");
                    else if (p.ExitCode == 2)
                    {
                        Process.Start(new ProcessStartInfo { FileName = _engineExe, Arguments = "nvprofile", WorkingDirectory = _engineDir, UseShellExecute = true, Verb = "runas" });
                        Toast("Requested Administrator elevation for NVIDIA Shader Heap.");
                    }
                    else Toast("NVIDIA Shader Heap exited with code " + p.ExitCode + ".");
                }
            }
            catch (Exception ex) { Toast("NVIDIA Shader Heap error: " + ex.Message); }
        }

        private void EnsureHighPerformanceGpuPreference()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                {
                    if (key == null) return;
                    if (File.Exists(_engineExe)) key.SetValue(_engineExe, "GpuPreference=2;", RegistryValueKind.String);
                    if (!string.IsNullOrWhiteSpace(_cfg.GameExe) && File.Exists(_cfg.GameExe))
                        key.SetValue(_cfg.GameExe, "GpuPreference=2;", RegistryValueKind.String);
                }
            }
            catch { }
        }

        private void LaunchGame()
        {
            if (_runningProc != null && !_runningProc.HasExited)
            {
                Toast("SHADDER v10 is already running (PID " + _runningProc.Id + ").");
                return;
            }
            _cfg.Save(_configPath);

            if (!File.Exists(_engineExe))
            {
                MessageBox.Show("Missing engine binary:\n" + _engineExe, "SHADDER v10", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            if (string.IsNullOrWhiteSpace(_cfg.GameExe) || !File.Exists(_cfg.GameExe))
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Select game_scarlett_master.exe",
                    Filter = "GTA VI Executable (game_scarlett_master.exe)|game_scarlett_master.exe|All Executables (*.exe)|*.exe"
                };
                if (dlg.ShowDialog() == true && File.Exists(dlg.FileName))
                {
                    _cfg.GameExe = dlg.FileName;
                    SyncAllControls();
                    _cfg.Save(_configPath);
                }
                else return;
            }

            EnsureHighPerformanceGpuPreference();
            Directory.CreateDirectory(_cfg.DataDir);
            Directory.CreateDirectory(_cfg.CacheDir);
            Directory.CreateDirectory(_cfg.LogDir);
            SyncWorldSmithDll();
            SyncSettingsIni();

            bool firstLaunch = !File.Exists(System.IO.Path.Combine(_cfg.CacheDir, "warm-manifest-v1.bin"))
                && !File.Exists(System.IO.Path.Combine(_cfg.CacheDir, "created-pipelines.bin"));

            var args = new StringBuilder();
            args.Append("run \"").Append(_cfg.GameExe).Append("\" --execute");
            args.Append(" --console ").Append(_cfg.ConsoleProfile == "series-x" ? "series-x" : "series-s");
            if (!string.IsNullOrWhiteSpace(_cfg.StreamBudgetMb) && _cfg.StreamBudgetMb != "default")
                args.Append(" --stream-budget ").Append(_cfg.StreamBudgetMb);
            if (!string.IsNullOrWhiteSpace(_cfg.CardBudgetMb) && _cfg.CardBudgetMb != "default")
                args.Append(" --card-budget ").Append(_cfg.CardBudgetMb);
            args.Append(" --");
            if (_cfg.SkipIntro) args.Append(" -skipToIIS");

            string logPath = System.IO.Path.Combine(_cfg.LogDir, "shadder-v10-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
            try
            {
                var oldLogs = new DirectoryInfo(_cfg.LogDir).GetFiles("shadder-v10-*.log").OrderByDescending(f => f.LastWriteTimeUtc).Skip(19).ToList();
                foreach (var f in oldLogs) { try { f.Delete(); } catch { } }
            }
            catch { }

            var psi = new ProcessStartInfo
            {
                FileName = _engineExe,
                Arguments = args.ToString(),
                WorkingDirectory = _engineDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            var stale = new List<string>();
            foreach (System.Collections.DictionaryEntry de in psi.EnvironmentVariables)
            {
                string k = de.Key != null ? de.Key.ToString() : "";
                if (k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase)) stale.Add(k);
            }
            foreach (var k in stale) psi.EnvironmentVariables.Remove(k);

            psi.EnvironmentVariables["LARP_LOG"] = "info";
            psi.EnvironmentVariables["NO_COLOR"] = "1";
            psi.EnvironmentVariables["LARP_GAME_DIR"] = System.IO.Path.GetDirectoryName(_cfg.GameExe);
            psi.EnvironmentVariables["LARP_DATA_DIR"] = _cfg.DataDir;
            psi.EnvironmentVariables["LARP_CACHE_DIR"] = _cfg.CacheDir;
            psi.EnvironmentVariables["LARP_SHADER_REPLACE"] = System.IO.Path.Combine(_engineDir, "shader-replace");
            psi.EnvironmentVariables["LARP_DLSS_PATH"] = System.IO.Path.Combine(_engineDir, "dlss");
            psi.EnvironmentVariables["LARP_FSR_PATH"] = System.IO.Path.Combine(_engineDir, "fsr");
            psi.EnvironmentVariables["LARP_XESS_PATH"] = System.IO.Path.Combine(_engineDir, "xess");
            string slDir = System.IO.Path.Combine(_engineDir, "streamline");
            if (Directory.Exists(slDir)) psi.EnvironmentVariables["LARP_STREAMLINE_DIR"] = slDir;
            string bindings = System.IO.Path.Combine(_engineDir, "bindings.ini");
            if (File.Exists(bindings)) psi.EnvironmentVariables["LARP_MNK_BINDINGS"] = bindings;
            psi.EnvironmentVariables["LARP_OVERLAY_THEME"] = "shadder";

            if (!string.IsNullOrWhiteSpace(_cfg.Resolution) && _cfg.Resolution != "default")
                psi.EnvironmentVariables["LARP_RESOLUTION"] = _cfg.Resolution;
            bool needUw = _cfg.UltrawidePatches
                || _cfg.Resolution == "1920x1200" || _cfg.Resolution == "1680x1050"
                || _cfg.Resolution == "1280x800" || _cfg.Resolution == "2560x1600"
                || _cfg.Resolution == "3840x2400" || _cfg.Resolution == "3440x1440";
            psi.EnvironmentVariables["LARP_ULTRAWIDE"] = needUw ? "1" : "0";
            if (_cfg.NoTearing) psi.EnvironmentVariables["LARP_NO_TEARING"] = "1";
            if (_cfg.VSync) psi.EnvironmentVariables["LARP_VSYNC"] = "1";

            if (_cfg.DlssPreset != "auto") psi.EnvironmentVariables["LARP_DLSS_PRESET"] = _cfg.DlssPreset;
            bool hasInt8 = _cfg.DlssInt8 != "off" && File.Exists(System.IO.Path.Combine(_engineDir, "dlss-int8", "dlssg_sm86.dll"));
            if (hasInt8)
            {
                psi.EnvironmentVariables["LARP_DLSS_INT8"] = _cfg.DlssInt8;
                psi.EnvironmentVariables["LARP_DLSS_INT8_DIR"] = System.IO.Path.Combine(_engineDir, "dlss-int8");
            }

            bool wantXessFg = _cfg.FrameGenerator == "xess" && _cfg.FrameGeneration != "off";
            if (wantXessFg)
            {
                string mult = _cfg.FrameGeneration == "4x" ? "4" : (_cfg.FrameGeneration == "3x" ? "3" : "2");
                psi.EnvironmentVariables["LARP_XESS_FG"] = mult;
            }
            else if (_cfg.FrameGenerator == "dlss" && _cfg.FrameGeneration != "off")
            {
                if (hasInt8)
                {
                    // Explicitly enable DLSS-INT8 native 2x/3x/4x MFG (zero overlay popup!)
                    psi.EnvironmentVariables["LARP_DLSS_INT8_FG"] = "1";
                }
                else
                {
                    string mfg = System.IO.Path.Combine(_engineDir, "mfg", "MFGUnlocker.dll");
                    if (!File.Exists(mfg)) mfg = System.IO.Path.Combine(_engineDir, "mfg", "winmm.dll");
                    if (File.Exists(mfg))
                    {
                        psi.EnvironmentVariables["LARP_MFG_UNLOCKER"] = mfg;
                        EnsureMfgUnlockerSilent();
                    }
                }
            }
            if (_cfg.FgFpsCap != "off") psi.EnvironmentVariables["LARP_FG_FPS_CAP"] = _cfg.FgFpsCap;

            psi.EnvironmentVariables["LARP_RT"] = "hardware";
            if (_cfg.RtMinimizeMemory == "on") psi.EnvironmentVariables["LARP_RT_MINIMIZE_MEMORY"] = "1";
            else if (_cfg.RtMinimizeMemory == "off") psi.EnvironmentVariables["LARP_RT_MINIMIZE_MEMORY"] = "0";
            if (!string.IsNullOrWhiteSpace(_cfg.RtPositionsMb)) psi.EnvironmentVariables["LARP_RT_POSITIONS_MB"] = _cfg.RtPositionsMb;
            if (_cfg.RtFastTrace == "off") psi.EnvironmentVariables["LARP_RT_FAST_TRACE"] = "0";
            else if (_cfg.RtFastTrace == "all") psi.EnvironmentVariables["LARP_RT_FAST_TRACE"] = "all";
            if (_cfg.KeptMipsMb != "default") psi.EnvironmentVariables["LARP_KEPT_MIPS_MB"] = _cfg.KeptMipsMb;
            if (!string.IsNullOrWhiteSpace(_cfg.ArenaKeepMb)) psi.EnvironmentVariables["LARP_ARENA_KEEP"] = _cfg.ArenaKeepMb;
            if (_cfg.Anisotropy != "1") psi.EnvironmentVariables["LARP_ANISOTROPY"] = _cfg.Anisotropy;
            if (_cfg.MipBias != "auto") psi.EnvironmentVariables["LARP_MIP_BIAS"] = _cfg.MipBias;
            if (_cfg.DStorageCacheGb != "default") psi.EnvironmentVariables["LARP_DSTORAGE_CACHE_GB"] = _cfg.DStorageCacheGb;

            psi.EnvironmentVariables["LARP_FMA_SPLIT"] = _cfg.FmaSplit ? "1" : "0";
            psi.EnvironmentVariables["LARP_HAIR_TILE_SHADOWS"] = _cfg.HairTileShadows ? "1" : "0";
            if (_cfg.WeatherFix) psi.EnvironmentVariables["LARP_WEATHER_FIX"] = "1";
            if (_cfg.SubrenderWorkers != "auto") psi.EnvironmentVariables["LARP_SUBRENDER_WORKERS"] = _cfg.SubrenderWorkers;
            else psi.EnvironmentVariables["LARP_SUBRENDER_WORKERS"] = Math.Min(8, Math.Max(5, HardwareInfo.Current.LogicalThreads / 2)).ToString(CultureInfo.InvariantCulture);
            psi.EnvironmentVariables["LARP_LAZY_PIPELINES"] = _cfg.LazyPipelines ? "1" : "0";
            psi.EnvironmentVariables["LARP_PERF_OVERLAY"] = _cfg.PerfOverlayOnStart ? "1" : "0";
            if (_cfg.HidePipelineBanner) psi.EnvironmentVariables["LARP_HIDE_PIPELINE_BANNER"] = "1";
            if (!_cfg.AsyncCompute) psi.EnvironmentVariables["LARP_ASYNC_COMPUTE"] = "0";
            if (!_cfg.ParachuteGuard) psi.EnvironmentVariables["LARP_PARACHUTE_GUARD"] = "0";
            if (_cfg.GpuCrashDiagnostics) psi.EnvironmentVariables["LARP_D3D12_DRED"] = "1";
            if (_cfg.GameLanguage != "auto") psi.EnvironmentVariables["LARP_GAME_LANGUAGE"] = _cfg.GameLanguage;

            var owned = new List<string>();
            if (_cfg.UltimateEdition) owned.Add("9PN4LLBR8RCH");
            if (_cfg.ViceCityPack) owned.Add("9PLVSSH8849X");
            if (owned.Count > 0) psi.EnvironmentVariables["LARP_OWNED"] = string.Join(",", owned);

            if (!_cfg.EnableWorldSmith)
            {
                string modsDir = System.IO.Path.Combine(_engineDir, "mods");
                bool anyOtherMod = Directory.Exists(modsDir) && Directory.GetFiles(modsDir, "*.dll").Length > 0;
                if (!anyOtherMod) psi.EnvironmentVariables["LARP_NO_MODS"] = "1";
            }

            if (_cfg.DsInput == "native") { psi.EnvironmentVariables["LARP_DUALSENSE"] = "native"; psi.EnvironmentVariables["LARP_DS_SDL"] = "0"; }
            else if (_cfg.DsInput == "sdl") { psi.EnvironmentVariables["LARP_DUALSENSE"] = "auto"; psi.EnvironmentVariables["LARP_DS_SDL"] = "1"; }
            if (!_cfg.DsTriggers) psi.EnvironmentVariables["LARP_DS_TRIGGERS"] = "0";
            if (!_cfg.DsHaptics) psi.EnvironmentVariables["LARP_DS_HAPTICS"] = "0";
            if (!string.IsNullOrWhiteSpace(_cfg.DsTriggerStrength)) psi.EnvironmentVariables["LARP_DS_TRIGGER_STRENGTH"] = _cfg.DsTriggerStrength;

            if (!string.IsNullOrWhiteSpace(_cfg.ExtraSwitches))
            {
                foreach (var tok in _cfg.ExtraSwitches.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = tok.IndexOf('=');
                    if (eq > 0) psi.EnvironmentVariables[tok.Substring(0, eq)] = tok.Substring(eq + 1);
                }
            }

            try
            {
                var hw = HardwareInfo.Current;
                File.WriteAllText(logPath,
                    "# SHADDER v10.0 — " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " | " + hw.GpuShortName + " (" + hw.VramLabel + ") | " + hw.CpuShortName + " | " + _cfg.Resolution + " " + _cfg.Upscaler + " " + _cfg.UpscalerMode + " FG=" + _cfg.FrameGenerator + " " + _cfg.FrameGeneration + "\r\n",
                    new UTF8Encoding(false));

                var recent = new Queue<string>();
                var logLock = new object();
                _sessionStartUtc = DateTime.UtcNow;
                var proc = Process.Start(psi);
                if (proc == null) return;
                _runningProc = proc;
                if (_cfg.AboveNormalPriority) { try { proc.PriorityClass = ProcessPriorityClass.AboveNormal; } catch { } }

                Action<string> append = (line) =>
                {
                    if (line == null) return;
                    lock (logLock)
                    {
                        if (!string.IsNullOrWhiteSpace(line))
                        {
                            recent.Enqueue(line);
                            while (recent.Count > 18) recent.Dequeue();
                        }
                        try { File.AppendAllText(logPath, line + "\r\n"); } catch { }
                    }
                };
                proc.OutputDataReceived += (s, ev) => append(ev.Data);
                proc.ErrorDataReceived += (s, ev) => { if (ev.Data != null) append("[ERR] " + ev.Data); };
                proc.EnableRaisingEvents = true;
                proc.Exited += (s, ev) =>
                {
                    int exitCode = 0;
                    try { exitCode = proc.ExitCode; } catch { }
                    double secs = (DateTime.UtcNow - _sessionStartUtc).TotalSeconds;
                    RecordSessionHistory(logPath, secs);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _runningProc = null;
                        SetRunningUi(false, 0, false);
                        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                        RefreshTelemetryUI();
                        if ((exitCode != 0 && secs < 60.0) || secs < 4.0)
                        {
                            string tail;
                            lock (logLock) { tail = string.Join("\n", recent.ToArray()); }
                            var open = MessageBox.Show(
                                "SHADDER v10 exited early (code " + exitCode + " after " + secs.ToString("0.0", CultureInfo.InvariantCulture) + "s).\n\n" +
                                (string.IsNullOrWhiteSpace(tail) ? "Check Windows Defender or VC++ 2015-2022 Redistributable (x64)." : tail) +
                                "\n\nOpen full log file?",
                                "SHADDER v10 — Startup Notice", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                            if (open == MessageBoxResult.Yes && File.Exists(logPath))
                                try { Process.Start(new ProcessStartInfo { FileName = logPath, UseShellExecute = true }); } catch { }
                        }
                    }));
                };
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                SetRunningUi(true, proc.Id, firstLaunch);
                Toast(firstLaunch
                    ? "SHADDER v10 launched — First-run shader build (1–4 min), please wait!"
                    : "SHADDER v10 launched — F7 First-Person • F9 Compact/Full HUD • F10 Settings");

                if (_cfg.AutoMinimize)
                {
                    var minTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                    minTimer.Tick += (ms, me) =>
                    {
                        minTimer.Stop();
                        if (_runningProc != null && !_runningProc.HasExited) WindowState = WindowState.Minimized;
                    };
                    minTimer.Start();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to launch SHADDER v10:\n" + ex.Message, "SHADDER v10", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void StopGame()
        {
            try
            {
                if (_runningProc != null && !_runningProc.HasExited)
                {
                    _runningProc.Kill();
                    Toast("Stopped SHADDER v10 process.");
                }
            }
            catch { }
        }

        private void SetRunningUi(bool running, int pid, bool warming)
        {
            _playBtn.IsEnabled = !running;
            _stopBtn.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            var dotBrush = running ? B("#FF2E93") : B("#4ADE80");
            _sidebarStatusDot.Fill = dotBrush;
            _barStatusDot.Fill = dotBrush;
            _sidebarVersionText.Text = running ? ("Running (PID " + pid + ")") : "v10.0";
            _barStatusTitle.Text = running ? (warming ? "Warming Pipelines..." : "Running SHADDER v10") : "Runtime Ready";
            _barStatusSub.Text = running ? ("PID " + pid) : "v10.0";
        }

        private void TickStatus()
        {
            HardwareInfo.Current.RefreshMemory();
            if (_barRamSub != null) _barRamSub.Text = HardwareInfo.Current.AvailRamGb + " GB Available";
            if (_runningProc != null && !_runningProc.HasExited)
            {
                var span = DateTime.UtcNow - _sessionStartUtc;
                _barStatusSub.Text = string.Format(CultureInfo.InvariantCulture, "PID {0} \u2022 {1:mm\\:ss}", _runningProc.Id, span);
            }
            if (_prepProc != null && !_prepProc.HasExited && _prepOverlay.Visibility == Visibility.Visible)
            {
                var span = DateTime.UtcNow - _prepStartUtc;
                _prepElapsedText.Text = "Elapsed " + span.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
            }
        }

        private void RunShaderPrep(bool balanced)
        {
            if (_prepProc != null && !_prepProc.HasExited) return;
            if (!File.Exists(_engineExe) || !File.Exists(_cfg.GameExe))
            {
                MessageBox.Show("Select game_scarlett_master.exe first.", "SHADDER v10", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                Directory.CreateDirectory(_cfg.CacheDir);
                _prepBalanced = balanced;
                _prepStartUtc = DateTime.UtcNow;
                _prepTitle.Text = balanced ? "Compiling Pipelines" : "Pre-Warming Shaders";
                _prepSubtitle.Text = balanced ? "Building shaders and graphics pipelines..." : "Translating shaders into SHADDER v10 cache...";
                _prepPctText.Text = "0%";
                _prepCountText.Text = "Initializing cache...";
                _prepElapsedText.Text = "Elapsed 00:00:00";
                _prepBarFill.Width = 18;
                _prepCancelBtn.Content = "Cancel & Return";
                SetPrepStepState(0, "Starting...");
                _prepOverlay.Visibility = Visibility.Visible;

                string args = "prepare-shaders \"" + _cfg.GameExe + "\"" + (balanced ? " --prepare-mode balanced" : "");
                var psi = new ProcessStartInfo
                {
                    FileName = _engineExe,
                    Arguments = args,
                    WorkingDirectory = _engineDir,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                psi.EnvironmentVariables["NO_COLOR"] = "1";
                psi.EnvironmentVariables["LARP_LOG"] = "info";
                psi.EnvironmentVariables["LARP_CACHE_DIR"] = _cfg.CacheDir;
                psi.EnvironmentVariables["LARP_SHADER_REPLACE"] = System.IO.Path.Combine(_engineDir, "shader-replace");
                psi.EnvironmentVariables["LARP_GAME_DIR"] = System.IO.Path.GetDirectoryName(_cfg.GameExe);
                psi.EnvironmentVariables["LARP_FMA_SPLIT"] = _cfg.FmaSplit ? "1" : "0";

                var proc = Process.Start(psi);
                if (proc == null) { _prepOverlay.Visibility = Visibility.Collapsed; return; }
                _prepProc = proc;

                Action<string> handleLine = (line) =>
                {
                    if (string.IsNullOrWhiteSpace(line)) return;
                    long done = -1, total = -1;
                    int stage = 0;
                    var m1 = Regex.Match(line, @"PROGRESS\s+(\d+)/(\d+)");
                    var m2 = Regex.Match(line, @"programs\s+(\d+)\s+translated\s+of\s+(\d+)");
                    var m3 = Regex.Match(line, @"(\d+)\s*/\s*(\d+)");
                    if (m1.Success) { done = long.Parse(m1.Groups[1].Value); total = long.Parse(m1.Groups[2].Value); }
                    else if (m2.Success) { done = long.Parse(m2.Groups[1].Value); total = long.Parse(m2.Groups[2].Value); }
                    else if (line.IndexOf("pipeline", StringComparison.OrdinalIgnoreCase) >= 0 && m3.Success)
                    {
                        done = long.Parse(m3.Groups[1].Value); total = long.Parse(m3.Groups[2].Value); stage = 1;
                    }
                    if (line.IndexOf("pipeline", StringComparison.OrdinalIgnoreCase) >= 0 && stage == 0 && _prepBalanced)
                        stage = 1;
                    else if (line.IndexOf("cache", StringComparison.OrdinalIgnoreCase) >= 0 && line.IndexOf("saved", StringComparison.OrdinalIgnoreCase) >= 0)
                        stage = 2;

                    if (done >= 0 && total > 0)
                    {
                        double pct = Math.Min(100.0, Math.Max(0.0, (double)done * 100.0 / total));
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            double trackW = _prepBarTrack.ActualWidth > 40 ? _prepBarTrack.ActualWidth : 680;
                            _prepBarFill.Width = Math.Max(14, trackW * (pct / 100.0));
                            _prepPctText.Text = ((int)Math.Round(pct)) + "%";
                            _prepCountText.Text = done + " / " + total;
                            SetPrepStepState(stage, done + " / " + total);
                        }));
                    }
                };
                proc.OutputDataReceived += (s, ev) => handleLine(ev.Data);
                proc.ErrorDataReceived += (s, ev) => handleLine(ev.Data);
                proc.EnableRaisingEvents = true;
                proc.Exited += (s, ev) =>
                {
                    int code = 0;
                    try { code = proc.ExitCode; } catch { }
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _prepProc = null;
                        if (_prepOverlay.Visibility != Visibility.Visible) return;
                        if (code == 0)
                        {
                            double trackW = _prepBarTrack.ActualWidth > 40 ? _prepBarTrack.ActualWidth : 680;
                            _prepBarFill.Width = trackW;
                            _prepPctText.Text = "100%";
                            _prepSubtitle.Text = "Shader cache is warm and ready to play!";
                            SetPrepStepState(4, "Done");
                            _prepCancelBtn.Content = "Done — Back to Launcher";
                            Toast("Shader & pipeline pre-warm finished!");
                        }
                        else
                        {
                            _prepSubtitle.Text = "Preparation finished with exit code " + code + ".";
                            _prepCancelBtn.Content = "Back to Launcher";
                        }
                    }));
                };
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                _prepOverlay.Visibility = Visibility.Collapsed;
                Toast("Pre-warm failed: " + ex.Message);
            }
        }

        private void CancelShaderPrep()
        {
            try { if (_prepProc != null && !_prepProc.HasExited) _prepProc.Kill(); } catch { }
            _prepProc = null;
            _prepOverlay.Visibility = Visibility.Collapsed;
        }

        private void ImportSavesFromFolder()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select any folder containing existing GTA VI saves (click Open inside the folder)",
                ValidateNames = false,
                CheckFileExists = false,
                CheckPathExists = true,
                FileName = "Select Saves Folder"
            };
            if (dlg.ShowDialog() != true) return;
            string src = System.IO.Path.GetDirectoryName(dlg.FileName);
            if (string.IsNullOrEmpty(src) || !Directory.Exists(src)) { Toast("Selected folder not found."); return; }
            if (string.Equals(System.IO.Path.GetFullPath(src).TrimEnd('\\'), System.IO.Path.GetFullPath(_cfg.DataDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                Toast("Selected folder is already your SHADDER v10 saves folder.");
                return;
            }
            try
            {
                int copied = 0;
                foreach (var file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
                {
                    string rel = file.Substring(src.Length).TrimStart('\\', '/');
                    string dst = System.IO.Path.Combine(_cfg.DataDir, rel);
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dst));
                    File.Copy(file, dst, true);
                    copied++;
                }
                Toast("Imported " + copied + " save files into SHADDER v10\\data.");
            }
            catch (Exception ex) { Toast("Import error: " + ex.Message); }
        }

        private void ParseLogStats(string logPath, out string fps, out string p95, out string vram, out string detail)
        {
            fps = "--"; p95 = "--"; vram = "--"; detail = "No telemetry samples in log yet.";
            if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath)) return;
            try
            {
                string lastFpsLine = null, lastPresentLine = null, lastVramLine = null;
                using (var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    fs.Seek(Math.Max(0, fs.Length - 262144), SeekOrigin.Begin);
                    using (var sr = new StreamReader(fs))
                    {
                        string line;
                        while ((line = sr.ReadLine()) != null)
                        {
                            if (line.Contains("ms/frame")) lastFpsLine = line;
                            else if (line.Contains("times between presents")) lastPresentLine = line;
                            else if (line.Contains("card_mb=")) lastVramLine = line;
                        }
                    }
                }
                var sb = new StringBuilder();
                sb.AppendLine("Log: " + System.IO.Path.GetFileName(logPath));
                if (lastFpsLine != null)
                {
                    var m = Regex.Match(lastFpsLine, @"([0-9.]+)\s*fps");
                    if (m.Success) fps = m.Groups[1].Value + " fps";
                    sb.AppendLine("Frame Rate: " + lastFpsLine.Trim());
                }
                if (lastPresentLine != null)
                {
                    var m = Regex.Match(lastPresentLine, @"95th percentile ([0-9.]+)");
                    if (m.Success) p95 = m.Groups[1].Value + " ms";
                    sb.AppendLine("Pacing: " + lastPresentLine.Trim());
                }
                if (lastVramLine != null)
                {
                    var m = Regex.Match(lastVramLine, @"card_mb=(\d+)");
                    if (m.Success) vram = m.Groups[1].Value + " MB";
                    sb.AppendLine("VRAM: " + lastVramLine.Trim());
                }
                detail = sb.ToString().Trim();
            }
            catch { }
        }

        private void RecordSessionHistory(string logPath, double seconds)
        {
            try
            {
                if (seconds < 5.0) return;
                string fps, p95, vram, detail;
                ParseLogStats(logPath, out fps, out p95, out vram, out detail);
                string histPath = System.IO.Path.Combine(_cfg.LogDir, "sessions.tsv");
                string dur = TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
                string cfgTag = _cfg.Resolution + " " + _cfg.Upscaler.ToUpperInvariant() + " " + _cfg.UpscalerMode + " FG=" + _cfg.FrameGenerator + " " + _cfg.FrameGeneration;
                string row = string.Join("\t", new[] { DateTime.Now.ToString("yyyy-MM-dd HH:mm"), dur, cfgTag, fps, p95, vram });
                File.AppendAllText(histPath, row + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }

        private void RefreshTelemetryUI()
        {
            if (_telAvgFps == null) return;
            try
            {
                if (Directory.Exists(_cfg.LogDir))
                {
                    var latest = new DirectoryInfo(_cfg.LogDir).GetFiles("shadder-v10-*.log").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                    if (latest != null)
                    {
                        string fps, p95, vram, detail;
                        ParseLogStats(latest.FullName, out fps, out p95, out vram, out detail);
                        _telAvgFps.Text = fps;
                        _telP95Ms.Text = p95;
                        _telPeakVram.Text = vram;
                        _telRawSummary.Text = detail;
                    }
                }
                _sessionHistoryHost.Children.Clear();
                string histPath = System.IO.Path.Combine(_cfg.LogDir, "sessions.tsv");
                if (File.Exists(histPath))
                {
                    var rows = File.ReadAllLines(histPath).Where(l => !string.IsNullOrWhiteSpace(l)).Reverse().Take(12).ToList();
                    if (rows.Count > 0)
                    {
                        var firstCols = rows[0].Split('\t');
                        if (firstCols.Length >= 2) _telDuration.Text = firstCols[1];
                        foreach (var r in rows)
                        {
                            var cols = r.Split('\t');
                            if (cols.Length < 6) continue;
                            var line = new Border
                            {
                                Background = B("#16FFFFFF"),
                                CornerRadius = new CornerRadius(9),
                                Padding = new Thickness(14, 10, 14, 10),
                                Margin = new Thickness(0, 0, 0, 7)
                            };
                            var g = new Grid();
                            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
                            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
                            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
                            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
                            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
                            string[] colors = { "#C8C0DF", "#FBBF24", "#FFFFFF", "#4ADE80", "#38BDF8", "#F472B6" };
                            for (int i = 0; i < 6; i++)
                            {
                                var tb = new TextBlock { Text = cols[i], Foreground = B(colors[i]), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
                                Grid.SetColumn(tb, i);
                                g.Children.Add(tb);
                            }
                            line.Child = g;
                            _sessionHistoryHost.Children.Add(line);
                        }
                        return;
                    }
                }
                _sessionHistoryHost.Children.Add(new TextBlock { Text = "No completed play sessions logged yet.", Foreground = B("#9B91B8"), FontSize = 12.5 });
            }
            catch { }
        }

        private void OpenLatestLog()
        {
            try
            {
                if (!Directory.Exists(_cfg.LogDir)) return;
                var latest = new DirectoryInfo(_cfg.LogDir).GetFiles("shadder-v10-*.log").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (latest != null) Process.Start(new ProcessStartInfo { FileName = latest.FullName, UseShellExecute = true });
                else Toast("No log files yet.");
            }
            catch { }
        }

        private void OpenFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch { }
        }

        private void Toast(string msg)
        {
            if (_toastBanner == null) return;
            _toastText.Text = msg;
            var anim = new DoubleAnimationUsingKeyFrames();
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160))));
            anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2800))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3300))));
            _toastBanner.BeginAnimation(OpacityProperty, anim);
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application();
            app.Run(new MainWindow());
        }
    }
}
