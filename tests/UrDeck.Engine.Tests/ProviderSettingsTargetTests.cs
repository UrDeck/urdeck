// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Patrick Bigler

using System.Diagnostics;
using UrDeck.Engine.Diagnostics;
using UrDeck.Engine.Editor;
using UrDeck.Engine.Launch;
using UrDeck.Engine.Tests.Support;
using UrDeck.Sdk.Launch;
using Xunit;

namespace UrDeck.Engine.Tests;

public sealed class ProviderSettingsTargetTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "urdeck-settings-target-" + Guid.NewGuid().ToString("N"));
    private readonly string _logBefore = UrDeckLog.LogPath;
    private readonly Starter _starter = new();
    private readonly FakeTime _time = new();
    private readonly Launcher _launcher;
    private readonly List<string> _asked = [];

    public ProviderSettingsTargetTests()
    {
        Directory.CreateDirectory(_root);
        UrDeckLog.LogPath = Path.Combine(_root, "test.log");
        _launcher = new Launcher(_starter, _time);
    }

    public void Dispose()
    {
        UrDeckLog.LogPath = _logBefore;
        Directory.Delete(_root, recursive: true);
    }

    private static string Log => File.Exists(UrDeckLog.LogPath) ? File.ReadAllText(UrDeckLog.LogPath) : "";

    private sealed class Starter : IProcessStarter
    {
        public int Started { get; private set; }

        public void Start(ProcessStartInfo info) => Started++;
    }

    [Fact]
    public void TheBuilder_MakesTheTarget_AndParseReadsItBack()
    {
        string target = LaunchTarget.ProviderSettings("steam");

        Assert.Equal("urdeck://settings/providers/steam", target);
        Assert.True(LaunchTarget.TryParseProviderSettings(target, out string id));
        Assert.Equal("steam", id);
    }

    [Fact]
    public void AnIdThatNeedsEscaping_RoundTrips()
    {
        string target = LaunchTarget.ProviderSettings("my provider/é?#");

        Assert.DoesNotContain(' ', target);
        Assert.True(LaunchTarget.TryParseProviderSettings(target, out string id));
        Assert.Equal("my provider/é?#", id);
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("steam://open/friends")]
    [InlineData("urdeck://settings/other")]
    [InlineData("")]
    public void OtherTargets_AreNotProviderSettings(string text) =>
        Assert.False(LaunchTarget.TryParseProviderSettings(text, out _));

    [Fact]
    public void TheLauncher_HandsTheTargetToTheHandler_AndNotToTheShell()
    {
        _launcher.ProviderSettingsHandler = id =>
        {
            _asked.Add(id);
            return true;
        };

        Assert.True(_launcher.Launch(LaunchTarget.ProviderSettings("homeassistant")));

        Assert.Equal(["homeassistant"], _asked);
        Assert.Equal(0, _starter.Started);
    }

    [Fact]
    public void WithoutAHandler_TheLaunchFails_WithOneLogLine_AndNothingStarts()
    {
        Assert.False(_launcher.Launch(LaunchTarget.ProviderSettings("steam")));

        Assert.Equal(0, _starter.Started);
        Assert.Single(Log.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("steam", Log, StringComparison.Ordinal);
    }

    [Fact]
    public void ARepeatWithinASecond_IsAcceptedAndNotHandledAgain()
    {
        _launcher.ProviderSettingsHandler = id =>
        {
            _asked.Add(id);
            return true;
        };

        Assert.True(_launcher.Launch(LaunchTarget.ProviderSettings("steam")));
        _time.Advance(TimeSpan.FromMilliseconds(400));
        Assert.True(_launcher.Launch(LaunchTarget.ProviderSettings("steam")));
        _time.Advance(Launcher.RepeatGuard);
        Assert.True(_launcher.Launch(LaunchTarget.ProviderSettings("steam")));

        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public void ARefusingHandler_ReportsFailure()
    {
        _launcher.ProviderSettingsHandler = _ => false;

        Assert.False(_launcher.Launch(LaunchTarget.ProviderSettings("steam")));
    }

    [Fact]
    public void TheFocus_FindsTheProviderWhateverTheCase()
    {
        Assert.Equal("homeassistant", ProviderFocus.Resolve(["steam", "homeassistant"], "HomeAssistant"));
        Assert.Empty(Log);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("")]
    [InlineData(null)]
    public void AnUnknownOrEmptyId_FocusesNothing(string? id)
    {
        Assert.Null(ProviderFocus.Resolve(["steam"], id));

        if (!string.IsNullOrEmpty(id))
            Assert.Single(Log.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }
}
