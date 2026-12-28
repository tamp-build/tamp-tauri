namespace Tamp.Tauri.V2;

/// <summary>
/// Common knobs shared by every Tauri verb's settings class. Working directory + env overlay +
/// verbosity + an explicit override for the `tauri.conf.json` path the CLI consumes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Tool resolution:</b> Tauri's CLI ships as <c>@tauri-apps/cli</c> via npm. Adopters typically
/// resolve via <c>[FromNodeModules("tauri")]</c> which finds <c>node_modules/.bin/tauri(.cmd)</c>.
/// Other valid paths are <c>npx tauri</c> (slower per-invocation), or a globally-installed
/// <c>tauri-cli</c> binary from cargo (<c>cargo install tauri-cli</c>) — the wrapper doesn't
/// opine on which.
/// </para>
/// <para>
/// <b>Working directory matters.</b> Tauri resolves <c>tauri.conf.json</c> from cwd. Set
/// <see cref="WorkingDirectory"/> to the directory containing <c>src-tauri/</c> (typically
/// the repo root for a one-app repo, or the per-app subdirectory in a monorepo).
/// </para>
/// </remarks>
public abstract class TauriSettingsBase
{
    /// <summary>Working directory for the spawned tauri process. Typically the directory containing <c>src-tauri/</c>.</summary>
    public string? WorkingDirectory { get; set; }

    /// <summary>Per-invocation environment variables on top of the inherited environment.</summary>
    public Dictionary<string, string> EnvironmentVariables { get; } = new();

    /// <summary>
    /// Override the path to <c>tauri.conf.json</c> (<c>--config</c>). Useful for env-specific configs.
    /// Of the typed verbs only <c>tauri build</c> has this option; setting it on another verb throws when the
    /// command is planned.
    /// </summary>
    public string? ConfigPath { get; set; }

    /// <summary>Verbose output (<c>-v</c>). Set to 2 for <c>-vv</c>.</summary>
    public int Verbosity { get; set; }

    /// <summary>
    /// Skip prompts (<c>--ci</c>). Default true — most adopters use the wrapper from CI. Emitted only for the
    /// verbs that have the flag, <c>tauri build</c> and <c>tauri signer generate</c>; it has no effect on the others.
    /// </summary>
    public bool Ci { get; set; } = true;

    /// <summary>Whether this invocation carries <c>--ci</c>. The CLI rejects the flag on a verb that does not define it.</summary>
    private protected virtual bool EmitCi => false;

    /// <summary>Whether the verb defines <c>--config</c>.</summary>
    private protected virtual bool AcceptsConfig => false;

    /// <summary>Subclasses produce the verb token(s) + verb-specific arguments.</summary>
    protected abstract IEnumerable<string> BuildVerbArguments();

    /// <summary>Subclasses extend the secret list (e.g. <c>Tauri.Signer</c>'s key password).</summary>
    protected virtual IEnumerable<Secret> CollectSecrets() => Array.Empty<Secret>();

    /// <summary>Environment variables the verb itself needs. They go on the plan only, not back into <see cref="EnvironmentVariables"/>.</summary>
    private protected virtual void AddVerbEnvironment(IDictionary<string, string> environment) { }

    /// <summary>Reject a combination of settings and tool that cannot work.</summary>
    private protected virtual void ValidateFor(Tool tool) { }

    internal CommandPlan ToCommandPlan(Tool tool)
    {
        ValidateFor(tool);

        var args = new List<string>();
        args.AddRange(BuildVerbArguments());

        if (!string.IsNullOrEmpty(ConfigPath) && !AcceptsConfig)
            throw new InvalidOperationException(
                $"ConfigPath is set, but `tauri {args.FirstOrDefault()}` has no --config option. Remove SetConfigPath from this call.");
        if (!string.IsNullOrEmpty(ConfigPath)) { args.Add("--config"); args.Add(ConfigPath!); }
        if (Verbosity >= 2) args.Add("-vv");
        else if (Verbosity == 1) args.Add("-v");
        if (EmitCi) args.Add("--ci");

        var environment = new Dictionary<string, string>(EnvironmentVariables);
        AddVerbEnvironment(environment);

        return new CommandPlan
        {
            Executable = tool.Executable.Value,
            Arguments = args,
            Environment = environment,
            WorkingDirectory = WorkingDirectory ?? tool.WorkingDirectory,
            Secrets = CollectSecrets().ToList(),
        };
    }
}

/// <summary>Fluent setters for the common knobs.</summary>
public static class TauriSettingsBaseExtensions
{
    public static T SetWorkingDirectory<T>(this T s, string? cwd) where T : TauriSettingsBase { s.WorkingDirectory = cwd; return s; }
    public static T SetEnvironmentVariable<T>(this T s, string name, string value) where T : TauriSettingsBase { s.EnvironmentVariables[name] = value; return s; }
    public static T SetConfigPath<T>(this T s, string? path) where T : TauriSettingsBase { s.ConfigPath = path; return s; }
    public static T SetVerbosity<T>(this T s, int level) where T : TauriSettingsBase { s.Verbosity = level; return s; }
    public static T SetCi<T>(this T s, bool v = true) where T : TauriSettingsBase { s.Ci = v; return s; }
}

/// <summary>Settings for <c>tauri build</c> — produce desktop bundles.</summary>
public sealed class TauriBuildSettings : TauriSettingsBase
{
    /// <summary>Bundle types to produce (<c>--bundles</c>, comma-joined). Values: <c>app</c>, <c>dmg</c>, <c>deb</c>, <c>rpm</c>, <c>appimage</c>, <c>msi</c>, <c>nsis</c>, <c>updater</c>, <c>none</c>. Empty = Tauri picks per <c>tauri.conf.json</c>.</summary>
    public List<string> Bundles { get; } = new();

    /// <summary>Target triple (<c>--target</c>) — e.g. <c>x86_64-pc-windows-msvc</c>. Optional; defaults to host.</summary>
    public string? Target { get; set; }

    /// <summary>Skip the bundler step (<c>--no-bundle</c>) — just produce the binary. Useful for split build/bundle CI stages.</summary>
    public bool NoBundle { get; set; }

    /// <summary>Use debug profile (<c>--debug</c>). Default false (release).</summary>
    public bool Debug { get; set; }

    /// <summary>Cargo features forwarded to the underlying build (<c>--features</c>, comma-joined).</summary>
    public List<string> Features { get; } = new();

    /// <summary>Specific binary name to build (<c>--bin</c>). Useful for multi-bin workspaces.</summary>
    public string? Bin { get; set; }

    /// <summary>Custom build runner (<c>--runner</c>) — overrides the default cargo invocation.</summary>
    public string? Runner { get; set; }

    public TauriBuildSettings AddBundle(string type) { Bundles.Add(type); return this; }
    public TauriBuildSettings AddBundles(params string[] types) { Bundles.AddRange(types); return this; }
    public TauriBuildSettings SetTarget(string? triple) { Target = triple; return this; }
    public TauriBuildSettings SetNoBundle(bool v = true) { NoBundle = v; return this; }
    public TauriBuildSettings SetDebug(bool v = true) { Debug = v; return this; }
    public TauriBuildSettings AddFeature(string feature) { Features.Add(feature); return this; }
    public TauriBuildSettings AddFeatures(params string[] features) { Features.AddRange(features); return this; }

    /// <summary>
    /// Add the canonical Tauri custom-protocol cargo feature
    /// (<c>tauri/custom-protocol</c>). Without it, a release-built Tauri shell
    /// silently runs in dev mode at runtime — a notoriously expensive bug class
    /// to diagnose because everything compiles, signs, and packages fine.
    /// Idempotent — calling multiple times adds the feature only once.
    /// </summary>
    /// <remarks>
    /// Uses the workspace-qualified form <c>tauri/custom-protocol</c> which
    /// works regardless of whether the consuming crate is the workspace root
    /// or a workspace member. For non-workspace projects where the unqualified
    /// <c>custom-protocol</c> is sufficient, call <see cref="AddFeature"/>
    /// directly with that value.
    /// </remarks>
    public TauriBuildSettings EnableCustomProtocol()
    {
        const string Feature = "tauri/custom-protocol";
        if (!Features.Contains(Feature, StringComparer.Ordinal)) Features.Add(Feature);
        return this;
    }
    public TauriBuildSettings SetBin(string? name) { Bin = name; return this; }
    public TauriBuildSettings SetRunner(string? runner) { Runner = runner; return this; }

    private protected override bool EmitCi => Ci;
    private protected override bool AcceptsConfig => true;

    protected override IEnumerable<string> BuildVerbArguments()
    {
        yield return "build";
        if (Bundles.Count > 0) { yield return "--bundles"; yield return string.Join(",", Bundles); }
        if (!string.IsNullOrEmpty(Target)) { yield return "--target"; yield return Target!; }
        if (NoBundle) yield return "--no-bundle";
        if (Debug) yield return "--debug";
        if (Features.Count > 0) { yield return "--features"; yield return string.Join(",", Features); }
        if (!string.IsNullOrEmpty(Bin)) { yield return "--bin"; yield return Bin!; }
        if (!string.IsNullOrEmpty(Runner)) { yield return "--runner"; yield return Runner!; }
    }
}

/// <summary>Settings for <c>tauri info</c> — diagnostic snapshot of the local toolchain.</summary>
public sealed class TauriInfoSettings : TauriSettingsBase
{
    /// <summary>Skip the interactive section (<c>--interactive false</c>). Default true (we're typically in CI).</summary>
    public bool NonInteractive { get; set; } = true;

    public TauriInfoSettings SetNonInteractive(bool v = true) { NonInteractive = v; return this; }

    protected override IEnumerable<string> BuildVerbArguments()
    {
        yield return "info";
    }
}

/// <summary>Settings for <c>tauri icon</c> — generate platform icon sets from a source PNG.</summary>
public sealed class TauriIconSettings : TauriSettingsBase
{
    /// <summary>Source PNG path (positional arg). Required.</summary>
    public string? SourcePng { get; set; }

    /// <summary>Output directory (<c>--output</c>). Default: <c>src-tauri/icons/</c>.</summary>
    public string? Output { get; set; }

    /// <summary>Icon types to generate (<c>--ios-color</c>, <c>--png</c>, etc.). Most adopters use defaults.</summary>
    public List<string> ExtraFlags { get; } = new();

    public TauriIconSettings SetSourcePng(string path) { SourcePng = path; return this; }
    public TauriIconSettings SetOutput(string? path) { Output = path; return this; }
    public TauriIconSettings AddFlag(string flag) { ExtraFlags.Add(flag); return this; }

    protected override IEnumerable<string> BuildVerbArguments()
    {
        if (string.IsNullOrEmpty(SourcePng))
            throw new InvalidOperationException("SourcePng is required for tauri icon (set via SetSourcePng).");
        yield return "icon";
        yield return SourcePng!;
        if (!string.IsNullOrEmpty(Output)) { yield return "--output"; yield return Output!; }
        foreach (var f in ExtraFlags) yield return f;
    }
}

// ────────────────────────────────────────────────────────────────────────────
//  Signer (TAM-190 — landed in 0.2.0)
//
//  Tauri's updater signing relies on a minisign-style key pair. Two verbs:
//    `tauri signer generate -w <path>`   produces <path> (private) + <path>.pub
//    `tauri signer sign -f <key> <file>` writes <file>.sig alongside the artifact
//
//  They take their secrets in different ways:
//    sign      reads the key and its password from environment variables, so
//              neither is ever put on the command line.
//    generate  reads no variable. `-p/--password` is the only way to give it a
//              password, and with --ci it makes a key without one when -p is
//              missing.
// ────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Settings for <c>tauri signer generate</c> — produce a minisign key pair for use with
/// Tauri's updater. Writes the private key to <see cref="WriteKeysPath"/> and the public
/// key to <c>&lt;path&gt;.pub</c>.
/// </summary>
public sealed class TauriSignerGenerateSettings : TauriSettingsBase
{
    /// <summary>Path to write the private key (<c>-w / --write-keys</c>). Public key goes to <c>&lt;path&gt;.pub</c>.</summary>
    public string? WriteKeysPath { get; set; }

    /// <summary>Force-overwrite an existing key file (<c>-f / --force</c>).</summary>
    public bool Force { get; set; }

    /// <summary>
    /// Password protecting the private key (<c>--password</c>). Mutually exclusive with <see cref="NoPassword"/>.
    /// </summary>
    /// <remarks>
    /// <c>tauri signer generate</c> accepts the password on its command line only: it reads no environment
    /// variable, and its prompt needs a terminal. The value is masked in everything Tamp writes, but the operating
    /// system's process list shows it while the command runs. Generate the key on a machine you trust, not on a
    /// shared build agent.
    /// </remarks>
    public Secret? Password { get; set; }

    /// <summary>
    /// Make a key without a password. The CLI has no flag of that name; it makes such a key when it runs with
    /// <c>--ci</c> and gets no password, so this emits <c>--ci</c> whatever <see cref="TauriSettingsBase.Ci"/> says.
    /// Mutually exclusive with <see cref="Password"/>.
    /// </summary>
    /// <remarks>
    /// With neither <see cref="Password"/> nor this set, the default <c>--ci</c> also makes a key without a
    /// password. Set one of the two, so that the choice is visible in the build script.
    /// </remarks>
    public bool NoPassword { get; set; }

    public TauriSignerGenerateSettings SetWriteKeysPath(string path) { WriteKeysPath = path; return this; }
    public TauriSignerGenerateSettings SetForce(bool v = true) { Force = v; return this; }
    /// <summary>Set <see cref="Password"/>. A null secret throws: without a password the CLI would make an unprotected key.</summary>
    public TauriSignerGenerateSettings SetPassword(Secret secret)
    {
        Password = secret ?? throw new ArgumentNullException(nameof(secret),
            "The password secret is null, so the key would have no password. Use SetNoPassword if that is what you want.");
        return this;
    }
    public TauriSignerGenerateSettings SetNoPassword(bool v = true) { NoPassword = v; return this; }

    protected override IEnumerable<Secret> CollectSecrets() =>
        Password is null ? Array.Empty<Secret>() : new[] { Password };

    protected override IEnumerable<string> BuildVerbArguments()
    {
        if (string.IsNullOrEmpty(WriteKeysPath))
            throw new InvalidOperationException(
                "WriteKeysPath is required for `tauri signer generate` — set via SetWriteKeysPath.");
        if (Password is not null && NoPassword)
            throw new InvalidOperationException(
                "Password and NoPassword are mutually exclusive — pick one.");
        if (Password is not null && Password.Reveal().Length == 0)
            throw new InvalidOperationException(
                "Password is empty, so the key would have no password. Use SetNoPassword if that is what you want.");

        yield return "signer";
        yield return "generate";
        yield return "-w";
        yield return WriteKeysPath!;
        if (Force) yield return "-f";
        // One argument, not two: the CLI takes a separate value that starts with '-' for an option.
        if (Password is not null) yield return "--password=" + Password.Reveal();
    }

    private protected override bool EmitCi => Ci || NoPassword;

    private protected override void ValidateFor(Tool tool)
    {
        if (Password is null) return;
        var executable = tool.Executable.Value;
        var isBatchFile = executable.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
            || executable.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);
        if (isBatchFile && Password.Reveal().IndexOfAny(CmdSpecialCharacters) >= 0)
            throw new InvalidOperationException(
                $"The password contains a character that cmd.exe changes (one of \" % & | < > ^ or a line break), and " +
                $"{Path.GetFileName(executable)} is a batch file, so the key would get a different password. Use a password without these characters.");
    }

    private static readonly char[] CmdSpecialCharacters = ['"', '%', '&', '|', '<', '>', '^', '\r', '\n'];
}

/// <summary>
/// Settings for <c>tauri signer sign</c> — sign an artifact with a previously-generated minisign
/// private key, producing <c>&lt;file&gt;.sig</c> next to it.
/// </summary>
public sealed class TauriSignerSignSettings : TauriSettingsBase
{
    /// <summary>The file to sign (positional argument).</summary>
    public string? File { get; set; }

    /// <summary>
    /// Path to the private key file, as written by <c>tauri signer generate</c> (<c>-f / --private-key-path</c>).
    /// Set either this or <see cref="PrivateKeySecret"/>.
    /// </summary>
    /// <remarks>
    /// The CLI refuses a path when the environment also holds a key in <c>TAURI_SIGNING_PRIVATE_KEY</c>, even an
    /// empty one. In a build that has the variable, pass the key with <see cref="PrivateKeySecret"/> instead.
    /// </remarks>
    public string? PrivateKeyPath { get; set; }

    /// <summary>
    /// The private key itself: the text of the key file. Handed to the CLI in the <c>TAURI_SIGNING_PRIVATE_KEY</c>
    /// environment variable, never on the command line, and masked in Tamp's output.
    /// Set either this or <see cref="PrivateKeyPath"/>.
    /// </summary>
    public Secret? PrivateKeySecret { get; set; }

    /// <summary>
    /// The private key as plain text, or the path to its file. Text that is a key is handled as
    /// <see cref="PrivateKeySecret"/>, anything else as <see cref="PrivateKeyPath"/>.
    /// </summary>
    [Obsolete("Use PrivateKeyPath for a key file, or PrivateKeySecret for the key itself.")]
    public string? PrivateKey { get; set; }

    /// <summary>
    /// Password protecting the private key. Handed to the CLI in the <c>TAURI_SIGNING_PRIVATE_KEY_PASSWORD</c>
    /// environment variable — never with <c>-p</c>, which would put it on the command line.
    /// </summary>
    public Secret? Password { get; set; }

    /// <summary>Has no effect. <c>tauri signer sign</c> has no such flag and always replaces an existing <c>&lt;file&gt;.sig</c>.</summary>
    [Obsolete("Remove it: `tauri signer sign` has no force flag and always replaces an existing signature.")]
    public bool Force { get; set; }

    public TauriSignerSignSettings SetFile(string path) { File = path; return this; }

    /// <summary>Sign with the key in this file. See <see cref="PrivateKeyPath"/>.</summary>
    public TauriSignerSignSettings SetPrivateKeyPath(string path) { PrivateKeyPath = path; return this; }

    /// <summary>Sign with this key. See <see cref="PrivateKeySecret"/>.</summary>
    public TauriSignerSignSettings SetPrivateKey(Secret key) { PrivateKeySecret = key; return this; }

    /// <summary>See <see cref="PrivateKey"/>.</summary>
    [Obsolete("Use SetPrivateKeyPath(path) for a key file, or SetPrivateKey(Secret) for the key itself.")]
    public TauriSignerSignSettings SetPrivateKey(string keyOrPath) { PrivateKey = keyOrPath; return this; }

    public TauriSignerSignSettings SetPassword(Secret secret) { Password = secret; return this; }

    /// <summary>See <see cref="Force"/>.</summary>
    [Obsolete("Remove it: `tauri signer sign` has no force flag and always replaces an existing signature.")]
    public TauriSignerSignSettings SetForce(bool v = true) { Force = v; return this; }

    protected override IEnumerable<Secret> CollectSecrets() =>
        new[] { ResolveKey().Key, Password }.OfType<Secret>();

    protected override IEnumerable<string> BuildVerbArguments()
    {
        if (string.IsNullOrEmpty(File))
            throw new InvalidOperationException(
                "File is required for `tauri signer sign` — set via SetFile.");
        var (path, _) = ResolveKey();

        yield return "signer";
        yield return "sign";
        if (path is not null) { yield return "-f"; yield return path; }
        yield return File!;
    }

    private protected override void AddVerbEnvironment(IDictionary<string, string> environment)
    {
        // Both names: tauri-cli before 2.10 reads only TAURI_PRIVATE_KEY*, later versions prefer TAURI_SIGNING_*.
        if (ResolveKey().Key is { } key)
        {
            environment["TAURI_SIGNING_PRIVATE_KEY"] = key.Reveal();
            environment["TAURI_PRIVATE_KEY"] = key.Reveal();
        }
        if (Password is not null)
        {
            environment["TAURI_SIGNING_PRIVATE_KEY_PASSWORD"] = Password.Reveal();
            environment["TAURI_PRIVATE_KEY_PASSWORD"] = Password.Reveal();
        }
    }

    /// <summary>The one key source that is set: a path, or the key itself.</summary>
    private (string? Path, Secret? Key) ResolveKey()
    {
        var sources = new List<(string? Path, Secret? Key)>();
        if (!string.IsNullOrEmpty(PrivateKeyPath)) sources.Add((PrivateKeyPath, null));
        if (PrivateKeySecret is not null) sources.Add((null, PrivateKeySecret));
#pragma warning disable CS0618 // The obsolete property still has to work.
        if (!string.IsNullOrEmpty(PrivateKey))
            sources.Add(IsKeyText(PrivateKey) ? (null, new Secret("tauri-signing-private-key", PrivateKey)) : (PrivateKey, null));
#pragma warning restore CS0618

        return sources.Count switch
        {
            1 => sources[0],
            0 => throw new InvalidOperationException(
                "A private key is required for `tauri signer sign` — set the key file via SetPrivateKeyPath, or the key itself via SetPrivateKey(Secret)."),
            _ => throw new InvalidOperationException(
                "The private key is set more than once — use either SetPrivateKeyPath or SetPrivateKey(Secret)."),
        };
    }

    /// <summary>
    /// Whether <paramref name="value"/> is a key and not a path. A key file is one long base64 text (348 characters)
    /// of a minisign key, which starts with "untrusted comment:". Also true for a key that is damaged or already
    /// decoded: the CLI will refuse it, but it must not end up on the command line as a "path".
    /// </summary>
    private static bool IsKeyText(string value)
    {
        const string Comment = "untrusted comment:";
        const string CommentInBase64 = "dW50cnVzdGVkIGNvbW1lbnQ6";
        const int ShortestKey = 100;

        var text = value.Trim();
        return text.StartsWith(Comment, StringComparison.Ordinal)
            || text.StartsWith(CommentInBase64, StringComparison.Ordinal)
            || (text.Length >= ShortestKey && Convert.TryFromBase64String(text, new byte[text.Length], out _));
    }
}

/// <summary>Settings for <c>tauri migrate</c> — migrate a Tauri v1 project to v2.</summary>
public sealed class TauriMigrateSettings : TauriSettingsBase
{
    protected override IEnumerable<string> BuildVerbArguments() { yield return "migrate"; }
}

/// <summary>Raw escape hatch for verbs not yet typed (e.g. <c>tauri plugin</c>, <c>tauri init</c>).</summary>
public sealed class TauriRawSettings : TauriSettingsBase
{
    private readonly List<string> _args = new();
    public void AddArgs(IEnumerable<string> args) => _args.AddRange(args);
    protected override IEnumerable<string> BuildVerbArguments() => _args;
}
