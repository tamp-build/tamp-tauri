using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Tamp;
using Tamp.Tauri.V2;
using Xunit;

namespace Tamp.Tauri.V2.Tests;

public sealed class TauriTests
{
    private static Tool FakeTool() => new(AbsolutePath.Create("/fake/tauri"));

    private static int IndexOf(IReadOnlyList<string> args, string token)
    {
        for (var i = 0; i < args.Count; i++) if (args[i] == token) return i;
        return -1;
    }

    // ---- Build ----

    [Fact]
    public void Build_Bare_Has_Verb_And_Ci_Default()
    {
        Assert.Equal(new[] { "build", "--ci" }, Tauri.Build(FakeTool()).Arguments);
    }

    [Fact]
    public void Build_With_Bundles_And_Target()
    {
        var plan = Tauri.Build(FakeTool(), s => s
            .AddBundles("msi", "nsis")
            .SetTarget("x86_64-pc-windows-msvc"));
        Assert.Equal("msi,nsis", plan.Arguments[IndexOf(plan.Arguments, "--bundles") + 1]);
        Assert.Equal("x86_64-pc-windows-msvc", plan.Arguments[IndexOf(plan.Arguments, "--target") + 1]);
    }

    [Fact]
    public void Build_NoBundle_Plus_Debug_Plus_Features()
    {
        var plan = Tauri.Build(FakeTool(), s => s
            .SetNoBundle()
            .SetDebug()
            .AddFeatures("custom-protocol", "updater"));
        Assert.Contains("--no-bundle", plan.Arguments);
        Assert.Contains("--debug", plan.Arguments);
        Assert.Equal("custom-protocol,updater",
            plan.Arguments[IndexOf(plan.Arguments, "--features") + 1]);
    }

    [Fact]
    public void EnableCustomProtocol_Adds_Qualified_Feature()
    {
        var plan = Tauri.Build(FakeTool(), s => s.EnableCustomProtocol());
        Assert.Equal("tauri/custom-protocol",
            plan.Arguments[IndexOf(plan.Arguments, "--features") + 1]);
    }

    [Fact]
    public void EnableCustomProtocol_Is_Idempotent()
    {
        var plan = Tauri.Build(FakeTool(), s => s
            .EnableCustomProtocol()
            .EnableCustomProtocol()
            .EnableCustomProtocol());
        // Single feature, not "tauri/custom-protocol,tauri/custom-protocol,..."
        Assert.Equal("tauri/custom-protocol",
            plan.Arguments[IndexOf(plan.Arguments, "--features") + 1]);
    }

    [Fact]
    public void EnableCustomProtocol_Composes_With_Other_Features()
    {
        var plan = Tauri.Build(FakeTool(), s => s
            .AddFeature("updater")
            .EnableCustomProtocol()
            .AddFeature("devtools"));
        // Order is preserved; the qualified feature lands in the middle.
        Assert.Equal("updater,tauri/custom-protocol,devtools",
            plan.Arguments[IndexOf(plan.Arguments, "--features") + 1]);
    }

    [Fact]
    public void EnableCustomProtocol_Returns_Same_Instance_For_Chaining()
    {
        var s = new TauriBuildSettings();
        Assert.Same(s, s.EnableCustomProtocol());
    }

    [Fact]
    public void Build_Bin_Plus_Runner()
    {
        var plan = Tauri.Build(FakeTool(), s => s.SetBin("dasbook2").SetRunner("cargo-tauri"));
        Assert.Equal("dasbook2", plan.Arguments[IndexOf(plan.Arguments, "--bin") + 1]);
        Assert.Equal("cargo-tauri", plan.Arguments[IndexOf(plan.Arguments, "--runner") + 1]);
    }

    [Fact]
    public void Build_Disable_Ci_Mode()
    {
        var plan = Tauri.Build(FakeTool(), s => s.SetCi(false));
        Assert.DoesNotContain("--ci", plan.Arguments);
    }

    // ---- Info / Icon / Migrate / Raw ----

    [Fact]
    public void Info_Has_Only_The_Verb()
    {
        Assert.Equal(new[] { "info" }, Tauri.Info(FakeTool()).Arguments);
    }

    [Fact]
    public void Icon_Requires_SourcePng_And_Emits_Positional()
    {
        Assert.Throws<InvalidOperationException>(() => Tauri.Icon(FakeTool(), _ => { }));
        var plan = Tauri.Icon(FakeTool(), s => s.SetSourcePng("app-icon.png").SetOutput("src-tauri/icons"));
        Assert.Equal(new[] { "icon", "app-icon.png", "--output", "src-tauri/icons" }, plan.Arguments);
    }

    [Fact]
    public void Migrate_Has_Only_The_Verb()
    {
        Assert.Equal(new[] { "migrate" }, Tauri.Migrate(FakeTool()).Arguments);
    }

    [Fact]
    public void Ci_Is_Not_Emitted_For_A_Verb_Without_The_Flag_Even_When_Set()
    {
        Assert.Equal(new[] { "info" }, Tauri.Info(FakeTool(), s => s.SetCi()).Arguments);
    }

    [Fact]
    public void ConfigPath_On_A_Verb_Without_The_Option_Is_An_Error_That_Names_The_Verb()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Tauri.Info(FakeTool(), s => s.SetConfigPath("tauri.prod.conf.json")));
        Assert.Contains("tauri info", ex.Message);
    }

    [Theory]
    [InlineData("plugin", "android", "init")]
    [InlineData("build", "--", "--profile", "x")]
    public void Raw_Emits_Exactly_What_It_Was_Given(params string[] arguments)
    {
        Assert.Equal(arguments, Tauri.Raw(FakeTool(), arguments).Arguments);
    }

    [Fact]
    public void Raw_Rejects_Empty_Args()
    {
        Assert.Throws<ArgumentException>(() => Tauri.Raw(FakeTool()));
    }

    // ---- Signer (TAM-190) ----

    [Fact]
    public void Signer_Generate_Requires_WriteKeysPath()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Tauri.Signer.Generate(FakeTool(), s => { }).Arguments.ToList());
    }

    [Fact]
    public void Signer_Generate_Password_Is_Passed_As_An_Argument_And_Registered_As_A_Secret()
    {
        var pwd = new Secret("updater-key-pwd", "s3cret-key-pwd");
        var plan = Tauri.Signer.Generate(FakeTool(), s => s
            .SetWriteKeysPath("./keys/updater.key").SetPassword(pwd));
        Assert.Equal(
            new[] { "signer", "generate", "-w", "./keys/updater.key", "--password=s3cret-key-pwd", "--ci" },
            plan.Arguments);
        Assert.Equal(new[] { pwd }, plan.Secrets);
        // `signer generate` reads no variable, so setting one would only spread the password.
        Assert.Empty(plan.Environment);
    }

    [Fact]
    public void Signer_Generate_Force_Flag()
    {
        var plan = Tauri.Signer.Generate(FakeTool(), s => s
            .SetWriteKeysPath("./k.key").SetNoPassword().SetForce());
        Assert.Equal(new[] { "signer", "generate", "-w", "./k.key", "-f", "--ci" }, plan.Arguments);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Signer_Generate_NoPassword_Is_Ci_Without_A_Password(bool ci)
    {
        var plan = Tauri.Signer.Generate(FakeTool(), s => s
            .SetWriteKeysPath("./k.key").SetNoPassword().SetCi(ci));
        Assert.Equal(new[] { "signer", "generate", "-w", "./k.key", "--ci" }, plan.Arguments);
        Assert.Empty(plan.Environment);
    }

    [Fact]
    public void Signer_Generate_Password_And_NoPassword_Mutually_Exclusive()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Tauri.Signer.Generate(FakeTool(), s => s
                .SetWriteKeysPath("./k.key")
                .SetPassword(new Secret("p", "x"))
                .SetNoPassword()));
    }

    [Fact]
    public void Signer_Generate_Missing_Password_Value_Is_An_Error_Not_An_Unprotected_Key()
    {
        Assert.Throws<ArgumentNullException>(() =>
            Tauri.Signer.Generate(FakeTool(), s => s.SetWriteKeysPath("./k.key").SetPassword(null!)));
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Tauri.Signer.Generate(FakeTool(), s => s.SetWriteKeysPath("./k.key").SetPassword(new Secret("p", ""))));
        Assert.Contains("SetNoPassword", ex.Message);
    }

    [Theory]
    [InlineData("a%PATH%b")]
    [InlineData("a&b")]
    [InlineData("a^b")]
    [InlineData("a\"b")]
    public void Signer_Generate_Refuses_A_Password_That_A_Batch_File_Would_Change(string value)
    {
        CommandPlan Plan(string tool) => Tauri.Signer.Generate(
            new Tool(AbsolutePath.Create(tool)), s => s.SetWriteKeysPath("./k.key").SetPassword(new Secret("p", value)));

        var ex = Assert.Throws<InvalidOperationException>(() => Plan("/fake/tauri.cmd"));
        Assert.DoesNotContain(value, ex.Message);
        Assert.Contains("--password=" + value, Plan("/fake/tauri").Arguments);
    }

    // The text of a key file is base64 of a minisign key. This one is made up and cannot sign anything.
    private static readonly string MadeUpKey = Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(
        "untrusted comment: rsign encrypted secret key\n" + new string('A', 212) + "\n"));

    [Fact]
    public void Signer_Sign_Requires_File()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Tauri.Signer.Sign(FakeTool(), s => s.SetPrivateKeyPath("./k.key")));
    }

    [Fact]
    public void Signer_Sign_Requires_Exactly_One_Key()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Tauri.Signer.Sign(FakeTool(), s => s.SetFile("DasBook.msi")));
        Assert.Throws<InvalidOperationException>(() =>
            Tauri.Signer.Sign(FakeTool(), s => s
                .SetFile("DasBook.msi").SetPrivateKeyPath("./k.key").SetPrivateKey(new Secret("key", MadeUpKey))));
    }

    [Fact]
    public void Signer_Sign_Key_File_Is_The_F_Option()
    {
        var plan = Tauri.Signer.Sign(FakeTool(), s => s
            .SetPrivateKeyPath("./keys/updater.key")
            .SetFile("DasBook.msi"));
        Assert.Equal(new[] { "signer", "sign", "-f", "./keys/updater.key", "DasBook.msi" }, plan.Arguments);
        Assert.Empty(plan.Environment);
        Assert.Empty(plan.Secrets);
    }

    [Fact]
    public void Signer_Sign_Secrets_Go_Through_The_Environment_Only()
    {
        var key = new Secret("updater-key", MadeUpKey);
        var pwd = new Secret("updater-key-pwd", "s3cret-key-pwd");
        var settings = new TauriSignerSignSettings { File = "DasBook.msi", PrivateKeySecret = key, Password = pwd };
        var plan = Tauri.Signer.Sign(FakeTool(), settings);

        Assert.Equal(new[] { "signer", "sign", "DasBook.msi" }, plan.Arguments);
        Assert.Equal(new[] { key, pwd }, plan.Secrets);
        // The second pair is what tauri-cli 2.0 to 2.9 reads.
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["TAURI_SIGNING_PRIVATE_KEY"] = MadeUpKey,
                ["TAURI_SIGNING_PRIVATE_KEY_PASSWORD"] = "s3cret-key-pwd",
                ["TAURI_PRIVATE_KEY"] = MadeUpKey,
                ["TAURI_PRIVATE_KEY_PASSWORD"] = "s3cret-key-pwd",
            },
            plan.Environment);
        // The revealed values are on the plan, not left behind in the settings.
        Assert.Empty(settings.EnvironmentVariables);
    }

#pragma warning disable CS0618 // The obsolete members keep working, and do the right thing now.
    [Fact]
    public void Signer_Sign_Obsolete_PrivateKey_With_A_Path_Is_The_F_Option()
    {
        var plan = Tauri.Signer.Sign(FakeTool(), s => s
            .SetPrivateKey("./keys/updater.key").SetFile("DasBook.msi").SetForce());
        Assert.Equal(new[] { "signer", "sign", "-f", "./keys/updater.key", "DasBook.msi" }, plan.Arguments);
    }

    public static TheoryData<string> KeyTexts() => new()
    {
        MadeUpKey,
        MadeUpKey + "\n",
        MadeUpKey[..50],                                        // cut short
        "untrusted comment: rsign encrypted secret key\nAAAA",  // already decoded
        Convert.ToBase64String(new byte[120]),                  // some other key
    };

    [Theory]
    [MemberData(nameof(KeyTexts))]
    public void Signer_Sign_Obsolete_PrivateKey_With_A_Key_Is_Handled_As_A_Secret(string key)
    {
        var plan = Tauri.Signer.Sign(FakeTool(), s => s.SetPrivateKey(key).SetFile("DasBook.msi"));
        Assert.Equal(new[] { "signer", "sign", "DasBook.msi" }, plan.Arguments);
        Assert.Equal(key, plan.Environment["TAURI_SIGNING_PRIVATE_KEY"]);
        Assert.Equal(key, Assert.Single(plan.Secrets).Reveal());
    }
#pragma warning restore CS0618

    // ---- Common knobs ----

    [Fact]
    public void ConfigPath_Override()
    {
        var plan = Tauri.Build(FakeTool(), s => s.SetConfigPath("tauri.prod.conf.json"));
        Assert.Equal("tauri.prod.conf.json", plan.Arguments[IndexOf(plan.Arguments, "--config") + 1]);
    }

    [Fact]
    public void Verbosity_Maps_To_V_Flags()
    {
        var v1 = Tauri.Build(FakeTool(), s => s.SetVerbosity(1));
        var v2 = Tauri.Build(FakeTool(), s => s.SetVerbosity(2));
        Assert.Contains("-v", v1.Arguments);
        Assert.Contains("-vv", v2.Arguments);
    }

    [Fact]
    public void WorkingDirectory_Propagates()
    {
        var plan = Tauri.Build(FakeTool(), s => s.SetWorkingDirectory("/repo"));
        Assert.Equal("/repo", plan.WorkingDirectory);
    }

    // ---- ExternalBinPath helper ----

    [Fact]
    public void ExternalBinPath_Windows_Has_Exe_Suffix()
    {
        var p = Tauri.ExternalBinPath(
            AbsolutePath.Create("/repo/src-tauri"),
            "dasbook-service",
            "x86_64-pc-windows-msvc");
        Assert.EndsWith("dasbook-service-x86_64-pc-windows-msvc.exe",
            p.Value.Replace(System.IO.Path.DirectorySeparatorChar, '/'));
        Assert.Contains("binaries",
            p.Value.Replace(System.IO.Path.DirectorySeparatorChar, '/'));
    }

    [Fact]
    public void ExternalBinPath_Linux_No_Suffix()
    {
        var p = Tauri.ExternalBinPath(
            AbsolutePath.Create("/repo/src-tauri"),
            "dasbook-service",
            "x86_64-unknown-linux-gnu");
        Assert.EndsWith("dasbook-service-x86_64-unknown-linux-gnu",
            p.Value.Replace(System.IO.Path.DirectorySeparatorChar, '/'));
        Assert.False(p.Value.EndsWith(".exe"));
    }

    [Fact]
    public void ExternalBinPath_IsWindows_Explicit_Override()
    {
        // Force .exe on a non-Windows triple (rare but supported)
        var p = Tauri.ExternalBinPath(
            AbsolutePath.Create("/repo/src-tauri"),
            "sidecar",
            "custom-target",
            isWindows: true);
        Assert.EndsWith(".exe", p.Value);
    }

    [Fact]
    public void ExternalBinPath_Empty_Name_Rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            Tauri.ExternalBinPath(AbsolutePath.Create("/repo/src-tauri"), "", "x86_64-pc-windows-msvc"));
    }

    [Fact]
    public void ExternalBinPath_Empty_Target_Rejected_With_Helpful_Message()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            Tauri.ExternalBinPath(AbsolutePath.Create("/repo/src-tauri"), "dasbook-service", ""));
        Assert.Contains("target", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HostTargetTriple_Returns_Reasonable_Value()
    {
        var triple = Tauri.HostTargetTriple();
        Assert.NotEmpty(triple);
        // Should contain a recognizable arch token
        var hasArch = triple.Contains("x86_64") || triple.Contains("aarch64")
            || triple.Contains("i686") || triple.Contains("arm");
        Assert.True(hasArch, $"Expected arch token in '{triple}'");
        // And a platform marker for the runtime host
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            Assert.Contains("windows", triple);
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            Assert.Contains("linux", triple);
    }
}
