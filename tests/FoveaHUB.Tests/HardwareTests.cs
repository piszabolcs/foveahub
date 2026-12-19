using FoveaHub.Collection;
using FoveaHub.Detection;
using FoveaHub.Settings;
using LibreHardwareMonitor.Hardware;
using Xunit;

namespace FoveaHub.Tests;

/// <summary>Sensor names per vendor as LibreHardwareMonitorLib 0.9.6 creates them (from its source).</summary>
public class SensorMapTests
{
    private static SensorReading S(SensorType t, string n, double v) => new(t, n, v);

    private static readonly HwReading Nvidia = new("/gpu-nvidia/0", HwKind.GpuNvidia, "NVIDIA GeForce RTX 5070 Ti",
    [
        S(SensorType.Temperature, "GPU Core", 61), S(SensorType.Temperature, "GPU Memory Junction", 70),
        S(SensorType.Clock, "GPU Core", 2700), S(SensorType.Clock, "GPU Memory", 14001),
        S(SensorType.Load, "GPU Core", 97), S(SensorType.Load, "GPU Memory Controller", 64), S(SensorType.Load, "GPU Memory", 75),
        S(SensorType.Power, "GPU Package", 280), S(SensorType.SmallData, "GPU Memory Used", 12000), S(SensorType.SmallData, "GPU Memory Total", 16303),
        S(SensorType.Throughput, "GPU PCIe Rx", 2097152), S(SensorType.Throughput, "GPU PCIe Tx", 524288),
        S(SensorType.Control, "GPU Fan 1", 45), S(SensorType.Control, "GPU Fan 2", 47),
    ]);

    private static readonly HwReading AmdDgpu = new("/gpu-amd/0", HwKind.GpuAmd, "AMD Radeon RX 9070 XT",
    [
        S(SensorType.Temperature, "GPU Core", 58), S(SensorType.Temperature, "GPU Hot Spot", 77), S(SensorType.Temperature, "GPU Memory", 80),
        S(SensorType.Clock, "GPU Core", 2900), S(SensorType.Load, "GPU Core", 88),
        S(SensorType.Power, "GPU PPT", 290), S(SensorType.SmallData, "D3D Dedicated Memory Used", 9000),
        S(SensorType.SmallData, "D3D Dedicated Memory Total", 16368),
    ]);

    private static readonly HwReading AmdApu = new("/gpu-amd/1", HwKind.GpuAmd, "AMD Radeon(TM) Graphics",
    [
        S(SensorType.Load, "GPU Core", 3), S(SensorType.Power, "GPU Core", 8), S(SensorType.Power, "GPU SoC", 15),
        S(SensorType.SmallData, "GPU Memory Total", 512),
    ]);

    private static readonly HwReading IntelArc = new("/gpu-intel/0", HwKind.GpuIntel, "Intel(R) Arc(TM) B580 Graphics",
    [
        S(SensorType.Temperature, "GPU Core", 55), S(SensorType.Load, "GPU Render/Compute", 74), S(SensorType.Power, "GPU Package", 150),
        S(SensorType.Power, "GPU Total", 170), S(SensorType.SmallData, "GPU Memory Used", 6000), S(SensorType.SmallData, "GPU Memory Total", 12288),
    ]);

    private static readonly HwReading IntelIgpu = new("/gpu-intel/1", HwKind.GpuIntel, "Intel(R) UHD Graphics 770",
    [
        S(SensorType.Load, "D3D 3D", 12), S(SensorType.Power, "GPU Power", 6), S(SensorType.SmallData, "D3D Shared Memory Used", 800),
    ]);

    [Fact]
    public void An_unused_integrated_gpu_is_read_only_once()
    {
        HwReading[] both = [AmdCpu, AmdApu, Nvidia];
        Assert.True(SensorMap.NeedsRead(AmdApu.Id, [], "auto"));          // first read, for the choice list
        Assert.False(SensorMap.NeedsRead(AmdApu.Id, both, "auto"));
        Assert.False(SensorMap.NeedsRead(AmdApu.Id, both, Nvidia.Id));
        Assert.True(SensorMap.NeedsRead(AmdApu.Id, both, AmdApu.Id));     // the user chose it
        Assert.True(SensorMap.NeedsRead(Nvidia.Id, both, "auto"));
        Assert.True(SensorMap.NeedsRead(AmdCpu.Id, both, "auto"));
        Assert.True(SensorMap.NeedsRead(AmdApu.Id, [AmdCpu, AmdApu], "auto")); // the only GPU
    }
    private static readonly HwReading IntelHybridCpu = new("/intelcpu/0", HwKind.Cpu, "Intel Core i7-14700K",
    [
        S(SensorType.Load, "CPU Total", 35), S(SensorType.Load, "CPU Core Max", 90),
        S(SensorType.Temperature, "CPU Package", 72), S(SensorType.Temperature, "P-Core #1 Distance to TjMax", 30),
        S(SensorType.Power, "CPU Package", 140), S(SensorType.Power, "CPU Cores", 120),
        S(SensorType.Clock, "Bus Speed", 100), S(SensorType.Clock, "P-Core #1", 5500), S(SensorType.Clock, "P-Core #2", 5300),
        S(SensorType.Clock, "E-Core #1", 4200), S(SensorType.Clock, "E-Core #2", 4200),
    ]);

    private static readonly HwReading IntelOldCpu = new("/intelcpu/0", HwKind.Cpu, "Intel Core i5-9600K",
    [
        S(SensorType.Load, "CPU Total", 20), S(SensorType.Temperature, "Core Max", 66), S(SensorType.Power, "CPU Package", 70),
        S(SensorType.Clock, "CPU Core #1", 4600), S(SensorType.Clock, "CPU Core #2", 4400),
    ]);

    private static readonly HwReading AmdCpu = new("/amdcpu/0", HwKind.Cpu, "AMD Ryzen 5 7600",
    [
        S(SensorType.Load, "CPU Total", 25), S(SensorType.Temperature, "Core (Tctl/Tdie)", 63), S(SensorType.Power, "Package", 70),
        S(SensorType.Clock, "Cores (Average)", 4950), S(SensorType.Clock, "Core #1", 5100), S(SensorType.Clock, "Core #1 (Effective)", 300),
    ]);

    [Fact]
    public void Nvidia_values_and_the_extras()
    {
        var s = SensorMap.Build([AmdCpu, Nvidia], "auto");
        Assert.Equal("NVIDIA GeForce RTX 5070 Ti", s.GpuName);
        Assert.Equal(97, s.GpuLoadPct);
        Assert.Equal(70, s.GpuMemTempC);
        Assert.Equal(280, s.GpuPowerW);
        Assert.Equal(64, s.GpuMemCtrlLoadPct);
        Assert.Equal(12000, s.VramUsedMb);
        Assert.Equal(2.0, s.PcieRxMBs!.Value, 3);
        Assert.Equal(47, s.GpuFanPct);
        Assert.Equal(14001, s.GpuMemClockMhz);
    }

    [Fact]
    public void Amd_card_uses_ppt_hotspot_and_d3d_memory()
    {
        var s = SensorMap.Build([AmdCpu, AmdApu, AmdDgpu], "auto");
        Assert.Equal("AMD Radeon RX 9070 XT", s.GpuName);
        Assert.Equal(290, s.GpuPowerW);
        Assert.Equal(77, s.GpuHotspotC);
        Assert.Equal(80, s.GpuMemTempC);
        Assert.Equal(9000, s.VramUsedMb);
        Assert.Equal(16368, s.VramTotalMb);
        Assert.Null(s.GpuMemCtrlLoadPct);
    }

    [Fact]
    public void Intel_arc_load_falls_back_to_render_compute_and_counts_as_dedicated()
    {
        var s = SensorMap.Build([IntelHybridCpu, IntelIgpu, IntelArc], "auto");
        Assert.Equal("Intel(R) Arc(TM) B580 Graphics", s.GpuName);
        Assert.Equal(74, s.GpuLoadPct);
        Assert.Equal(150, s.GpuPowerW);
        Assert.False(SensorMap.IsIntegrated(IntelArc));
        Assert.True(SensorMap.IsIntegrated(IntelIgpu));
    }

    [Fact]
    public void Only_an_integrated_gpu_is_still_shown()
    {
        var s = SensorMap.Build([IntelOldCpu, IntelIgpu], "auto");
        Assert.Equal(12, s.GpuLoadPct);
        Assert.Equal(6, s.GpuPowerW);
    }

    [Fact]
    public void Intel_hybrid_cpu_clock_averages_p_and_e_cores()
    {
        var s = SensorMap.Build([IntelHybridCpu], "auto");
        Assert.Equal((5500 + 5300 + 4200 + 4200) / 4.0, s.CpuClockMhz);
        Assert.Equal(72, s.CpuTempC);
        Assert.Equal(140, s.CpuPowerW);
        Assert.Equal(90, s.CpuMaxCoreLoadPct);
    }

    [Fact]
    public void Older_intel_cpu_names_cpu_core_and_core_max()
    {
        var s = SensorMap.Build([IntelOldCpu], "auto");
        Assert.Equal(4500, s.CpuClockMhz);
        Assert.Equal(66, s.CpuTempC);
    }

    [Fact]
    public void Amd_cpu_uses_tctl_package_and_the_average_not_the_effective_clock()
    {
        var s = SensorMap.Build([AmdCpu], "auto");
        Assert.Equal(63, s.CpuTempC);
        Assert.Equal(70, s.CpuPowerW);
        Assert.Equal(4950, s.CpuClockMhz);
    }

    [Fact]
    public void Chosen_gpu_wins_and_a_missing_choice_falls_back_to_auto()
    {
        Assert.Equal("AMD Radeon(TM) Graphics", SensorMap.Build([Nvidia, AmdApu], "/gpu-amd/1").GpuName);
        Assert.Equal("NVIDIA GeForce RTX 5070 Ti", SensorMap.Build([Nvidia, AmdApu], "/gpu-amd/9").GpuName);
        var list = SensorMap.Gpus([AmdCpu, Nvidia, AmdApu]);
        Assert.Equal(2, list.Count);
        Assert.True(list.Single(g => g.Id == "/gpu-amd/1").Integrated);
    }

    [Fact]
    public void Zero_temperatures_without_the_driver_are_missing_not_zero()
    {
        var cpu = new HwReading("/amdcpu/0", HwKind.Cpu, "AMD", [S(SensorType.Temperature, "Core (Tctl/Tdie)", 0), S(SensorType.Power, "Package", 0)]);
        var s = SensorMap.Build([cpu], "auto");
        Assert.Null(s.CpuTempC);
        Assert.Null(s.CpuPowerW);
    }
}

public class NvmlTests
{
    [Theory]
    [InlineData(0UL, "none")]
    [InlineData(NvmlSource.GpuIdle, "idle")]
    [InlineData(NvmlSource.SwPowerCap, "power")]
    [InlineData(NvmlSource.SwPowerCap | NvmlSource.HwThermal, "thermal")]
    [InlineData(NvmlSource.HwPowerBrake | NvmlSource.SwPowerCap, "hw")]
    [InlineData(0x400UL, "none")]
    public void Throttle_reason_shows_the_most_serious(ulong bits, string key) => Assert.Equal(key, NvmlSource.ReasonKey(bits));
}

public class AiTests
{
    private static readonly AiSettings Settings = new();
    private static readonly HashSet<string> Black = new(FieldCatalog.BuiltInBlacklist, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Known_ai_program_counts_by_its_vram_alone()
    {
        var p = AiDetector.Pick([new(10, "ollama.exe", 5000, 0)], Settings, Black, false, null);
        Assert.Equal("ollama.exe", p?.Name);
    }

    [Fact]
    public void Unknown_program_needs_gpu_load_too_and_browsers_never_count()
    {
        Assert.Null(AiDetector.Pick([new(11, "someapp.exe", 4000, 5)], Settings, Black, false, null));
        Assert.Equal("someapp.exe", AiDetector.Pick([new(11, "someapp.exe", 4000, 80)], Settings, Black, false, null)?.Name);
        Assert.Null(AiDetector.Pick([new(12, "chrome.exe", 3000, 90)], Settings, Black, false, null));
        Assert.Null(AiDetector.Pick([new(13, "ollama.exe", 300, 90)], Settings, Black, false, null)); // below 1 GB
    }

    [Fact]
    public void The_game_itself_is_never_ai()
    {
        Assert.Null(AiDetector.Pick([new(42, "python.exe", 8000, 99)], Settings, Black, false, gamePid: 42));
    }

    [Fact]
    public void A_program_that_draws_frames_is_not_ai_unless_listed()
    {
        // A game the detector has not taken yet (light GPU load) must not become AI mode.
        Assert.Null(AiDetector.Pick([new(50, "LOTF2-Win64-Shipping.exe", 3900, 40)], Settings, Black, false, null, presenting: [50]));
        Assert.Equal("LOTF2-Win64-Shipping.exe", AiDetector.Pick([new(50, "LOTF2-Win64-Shipping.exe", 3900, 40)], Settings, Black, false, null)?.Name);
        // A known AI program with a window (e.g. LM Studio) still counts.
        Assert.Equal("LM Studio.exe", AiDetector.Pick([new(51, "LM Studio.exe", 6000, 90)], Settings, Black, false, null, presenting: [51])?.Name);
    }

    [Fact]
    public void Ai_mode_turns_on_after_3s_and_off_after_10s()
    {
        var d = new AiDetector();
        IReadOnlyList<GpuProcess> busy = [new(10, "llama-server.exe", 7000, 95)];
        d.Tick(0, busy, Settings, Black, false, null);
        d.Tick(2, busy, Settings, Black, false, null);
        Assert.False(d.Active);
        d.Tick(3.1, busy, Settings, Black, false, null);
        Assert.True(d.Active);
        Assert.Equal("llama-server.exe", d.ProcessName);
        d.Tick(5, [], Settings, Black, false, null);
        d.Tick(12, [], Settings, Black, false, null);
        Assert.True(d.Active);
        d.Tick(13.2, [], Settings, Black, false, null);
        Assert.False(d.Active);
    }

    [Fact]
    public void Switching_ai_mode_off_in_the_settings_ends_it_at_once()
    {
        var d = new AiDetector();
        IReadOnlyList<GpuProcess> busy = [new(10, "ollama.exe", 7000, 95)];
        d.Tick(0, busy, Settings, Black, false, null);
        d.Tick(4, busy, Settings, Black, false, null);
        Assert.True(d.Active);
        d.Tick(4.5, busy, new AiSettings { Enabled = false }, Black, false, null);
        Assert.False(d.Active);
    }

    [Fact]
    public void Ollama_ps_response_gives_name_and_vram_share()
    {
        const string json = """{"models":[{"name":"llama3.1:8b","model":"llama3.1:8b","size":6012954624,"size_vram":4509715968,"expires_at":"2026-12-15T10:00:00Z"}]}""";
        var m = ModelServers.ParseOllama(json).Single();
        Assert.Equal("llama3.1:8b", m.Name);
        Assert.Equal("llama3.1:8b · 75% GPU", OverlayModelBuilder.ModelText(new AiContext("ollama.exe", [m], TimeSpan.Zero, null, [])));
        Assert.Empty(ModelServers.ParseOllama("""{"models":[]}"""));
        Assert.Empty(ModelServers.ParseOllama("not json"));
        Assert.Empty(ModelServers.ParseOllama(null));
    }

    [Fact]
    public void Lm_studio_response_keeps_only_loaded_models()
    {
        const string json = """{"object":"list","data":[{"id":"qwen2.5-7b-instruct","type":"llm","state":"loaded"},{"id":"phi-4","type":"llm","state":"not-loaded"}]}""";
        var list = ModelServers.ParseLmStudio(json).ToList();
        Assert.Single(list);
        Assert.Equal("qwen2.5-7b-instruct (LM Studio)", OverlayModelBuilder.ModelText(new AiContext(null, list, TimeSpan.Zero, null, [])));
    }

    [Fact]
    public void Without_a_model_server_the_program_name_is_shown()
    {
        Assert.Equal("python", OverlayModelBuilder.ModelText(new AiContext("python.exe", [], TimeSpan.Zero, null, [])));
    }

    [Fact]
    public void Gpu_counters_sum_engines_per_type_and_memory_per_process_on_one_adapter()
    {
        const string L = "0x00000000_0x0001D2C3", Other = "0x00000000_0x0000AAAA";
        (string, double)[] engines =
        [
            ($"pid_100_luid_{L}_phys_0_eng_0_engtype_3D", 5),
            ($"pid_100_luid_{L}_phys_0_eng_1_engtype_Compute_0", 60),
            ($"pid_100_luid_{L}_phys_0_eng_2_engtype_Compute_0", 25),
            ($"pid_200_luid_{L}_phys_0_eng_0_engtype_3D", 3),
            ($"pid_300_luid_{Other}_phys_0_eng_0_engtype_3D", 99),
        ];
        (string, double)[] mem =
        [
            ($"pid_100_luid_{L}_phys_0", 6.0 * 1048576 * 1024),
            ($"pid_200_luid_{L}_phys_0", 300.0 * 1048576),
            ($"pid_300_luid_{Other}_phys_0", 900.0 * 1048576),
        ];
        var u = GpuCounters.Build(L, 8000, engines, mem, pid => pid == 100 ? "ollama.exe" : "steamwebhelper.exe");
        Assert.Equal(2, u.Processes.Count);
        var top = u.Processes[0];
        Assert.Equal("ollama.exe", top.Name);
        Assert.Equal(6144, top.DedicatedMb, 1);
        Assert.Equal(85, top.LoadPct, 1);   // compute engines 60 + 25
        Assert.Equal(85, u.AdapterLoadPct!.Value, 1);
        Assert.Equal("ollama 6.0 GB · steamwebhelper 0.3 GB", OverlayModelBuilder.TopVram(u.Processes));

        // dwm reports shared surfaces as its own (more than the card holds): left out
        (string, double)[] dwmMem = [($"pid_7_luid_{L}_phys_0", 9886.0 * 1048576)];
        Assert.Empty(GpuCounters.Build(L, 2920, [], dwmMem, _ => "dwm.exe").Processes);
    }
}
