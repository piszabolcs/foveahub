using GameOverlay.Collection;

namespace GameOverlay.Tests;

public class PresentMonCsvParserTests
{
    // Header and a real line captured from PresentMon 2.6.1 on the dev machine.
    private const string Header =
        "Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,TimeInQPC,MsBetweenSimulationStart,MsBetweenPresents,MsBetweenDisplayChange,MsInPresentAPI,MsRenderPresentLatency,MsUntilDisplayed,CPUStartQPC,MsBetweenAppStart,MsCPUBusy,MsCPUWait,MsGPULatency,MsGPUTime,MsGPUBusy,MsGPUWait,MsAnimationError,AnimationTime,MsFlipDelay,MsAllInputToPhotonLatency,MsClickToPhotonLatency";
    private const string Line =
        "claude.exe,18796,0x1C1782582E0,DXGI,0,0,0,Hardware Composed: Independent Flip,799724971403,NA,15.48570000000000,13.88250000000000,0.06150000000000,0.97430000000000,3.4666,799724817083,15.4935,15.4320,0.0615,0.2353,16.1710,0.8587,15.3123,NA,7.0278,NA,NA,NA";

    [Fact]
    public void Parses_line_after_header()
    {
        var p = new PresentMonCsvParser();
        Assert.Null(p.Parse(Header));
        var s = p.Parse(Line);
        Assert.NotNull(s);
        Assert.Equal("claude.exe", s!.Value.ProcessName);
        Assert.Equal(18796, s.Value.ProcessId);
        Assert.Equal(15.4857, s.Value.MsBetweenPresents, 4);
        Assert.Equal(0.8587, s.Value.MsGpuBusy!.Value, 4);
        Assert.Equal(799724817083, s.Value.TimestampQpc);
    }

    [Fact]
    public void Ignores_lines_before_header()
    {
        var p = new PresentMonCsvParser();
        Assert.Null(p.Parse(Line));
    }

    [Fact]
    public void Uses_header_names_not_positions()
    {
        var p = new PresentMonCsvParser();
        p.Parse("ProcessID,Extra,MsBetweenPresents,Application,CPUStartQPC,MsGPUBusy".Replace("ProcessID,", "Application2,ProcessID,"));
        // header must start with "Application," to be recognized
        p.Parse("Application,Foo,ProcessID,MsBetweenPresents,CPUStartQPC,MsGPUBusy");
        var s = p.Parse("game.exe,x,42,8.333,1000,NA");
        Assert.NotNull(s);
        Assert.Equal(42, s!.Value.ProcessId);
        Assert.Equal(8.333, s.Value.MsBetweenPresents, 3);
        Assert.Null(s.Value.MsGpuBusy);
    }

    [Theory]
    [InlineData("<unknown>,1,0,0,0,0")]
    [InlineData("game.exe,1,NA,0,0,0")]
    [InlineData("game.exe,1,0,0,0,0")]
    [InlineData("game.exe,1")]
    [InlineData("")]
    public void Rejects_unusable_lines(string line)
    {
        var p = new PresentMonCsvParser();
        p.Parse("Application,ProcessID,MsBetweenPresents,CPUStartQPC,MsGPUBusy,X");
        Assert.Null(p.Parse(line));
    }
}
