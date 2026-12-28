using System.Diagnostics;
using System.IO;
using Tamp;
using Xunit;
using Xunit.Abstractions;

namespace Tamp.Tauri.V2.Tests;

/// <summary>
/// A test that runs the real Tauri CLI. It is skipped unless <c>TAMP_TAURI_CLI_ROOT</c> names a directory in which
/// <c>npm install @tauri-apps/cli</c> was run. The verbs used here need neither Rust nor a Tauri project.
/// </summary>
public sealed class RealTauriFactAttribute : FactAttribute
{
    public const string RootVariable = "TAMP_TAURI_CLI_ROOT";

    public RealTauriFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(RootVariable)))
            Skip = $"Set {RootVariable} to a directory with node_modules/@tauri-apps/cli to run this test.";
    }
}

/// <summary>Runs what the wrapper emits through the real CLI. Every key and password is made up for the test.</summary>
public sealed class RealTauriCliTests : IDisposable
{
    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(180);

    private readonly ITestOutputHelper _output;
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("tamp-tauri-test-");

    public RealTauriCliTests(ITestOutputHelper output) => _output = output;

    public void Dispose() => _dir.Delete(recursive: true);

    private Tool Cli() => Tool.TryFromNodeModules(
            "tauri",
            AbsolutePath.Create(Environment.GetEnvironmentVariable(RealTauriFactAttribute.RootVariable)!),
            _dir.FullName)
        ?? throw new InvalidOperationException($"No tauri under {RealTauriFactAttribute.RootVariable}.");

    private string PathOf(string name) => Path.Combine(_dir.FullName, name);

    private string FileToSign()
    {
        File.WriteAllText(PathOf("App.msi"), "something to sign");
        return PathOf("App.msi");
    }

    private async Task RunExpecting(int exitCode, CommandPlan plan)
    {
        var clock = Stopwatch.StartNew();
        var result = await Task.Run(() => ProcessRunner.Capture(plan)).WaitAsync(HangGuard);
        var report = $"$ tauri {string.Join(' ', plan.Arguments)}\nexit {result.ExitCode} after {clock.Elapsed}\n"
            + string.Join('\n', result.Lines.Select(l => l.Text));
        _output.WriteLine(report);
        Assert.True(result.ExitCode == exitCode, $"Expected exit {exitCode}.\n{report}");
    }

    /// <summary>With <c>--help</c> at the end the CLI checks the arguments before it and does nothing else.</summary>
    private Task AssertCliAccepts(CommandPlan plan)
        => RunExpecting(0, plan with { Arguments = [.. plan.Arguments, "--help"] });

    [RealTauriFact]
    public async Task Default_Arguments_Of_Every_Verb_Are_Accepted()
    {
        var cli = Cli();
        File.WriteAllText(PathOf("tauri.prod.conf.json"), "{}");
        await AssertCliAccepts(Tauri.Build(cli, s => s.SetConfigPath("tauri.prod.conf.json")));
        await AssertCliAccepts(Tauri.Info(cli));
        await AssertCliAccepts(Tauri.Icon(cli, s => s.SetSourcePng("app-icon.png").SetOutput("icons")));
        await AssertCliAccepts(Tauri.Migrate(cli));
        await AssertCliAccepts(Tauri.Raw(cli, "plugin", "android", "init"));
        await AssertCliAccepts(Tauri.Signer.Generate(cli, s => s.SetWriteKeysPath("k.key").SetNoPassword().SetForce()));
        await AssertCliAccepts(Tauri.Signer.Sign(cli, s => s.SetPrivateKeyPath("k.key").SetFile("App.msi")));
    }

    [RealTauriFact]
    public async Task Generated_Key_Has_The_Password_It_Was_Given()
    {
        var cli = Cli();
        var file = FileToSign();
        // Starts with a hyphen and has a space: neither may change what the CLI receives.
        var password = new Secret("pw", "-made up-pw");
        await RunExpecting(0, Tauri.Signer.Generate(cli, s => s.SetWriteKeysPath(PathOf("k.key")).SetPassword(password)));

        await RunExpecting(0, Tauri.Signer.Sign(cli, s => s
            .SetPrivateKeyPath(PathOf("k.key")).SetFile(file).SetPassword(password)));
        Assert.True(File.Exists(file + ".sig"));
        await RunExpecting(1, Tauri.Signer.Sign(cli, s => s
            .SetPrivateKeyPath(PathOf("k.key")).SetFile(file).SetPassword(new Secret("pw", ""))));
    }

    [RealTauriFact]
    public async Task NoPassword_Makes_A_Key_With_An_Empty_Password()
    {
        var cli = Cli();
        await RunExpecting(0, Tauri.Signer.Generate(cli, s => s
            .SetWriteKeysPath(PathOf("k.key")).SetNoPassword().SetCi(false)));
        await RunExpecting(0, Tauri.Signer.Sign(cli, s => s
            .SetPrivateKeyPath(PathOf("k.key")).SetFile(FileToSign()).SetPassword(new Secret("pw", ""))));
    }

    [RealTauriFact]
    public async Task Sign_Takes_The_Key_From_The_Environment()
    {
        var cli = Cli();
        var file = FileToSign();
        var password = new Secret("pw", "made-up-pw");
        await RunExpecting(0, Tauri.Signer.Generate(cli, s => s.SetWriteKeysPath(PathOf("k.key")).SetPassword(password)));
        var keyText = File.ReadAllText(PathOf("k.key"));

        await RunExpecting(0, Tauri.Signer.Sign(cli, s => s
            .SetPrivateKey(new Secret("key", keyText)).SetFile(file).SetPassword(password)));
        Assert.True(File.Exists(file + ".sig"));

#pragma warning disable CS0618 // The obsolete setters must work with both kinds of value, and over an existing .sig.
        foreach (var keyOrPath in new[] { keyText, PathOf("k.key") })
            await RunExpecting(0, Tauri.Signer.Sign(cli, s => s
                .SetPrivateKey(keyOrPath).SetFile(file).SetPassword(password).SetForce()));
#pragma warning restore CS0618
    }
}
