namespace Copeland.TS.Backend.JavaScript;

/// <summary>Supported JavaScript text profiles.</summary>
public enum JavaScriptEmissionProfile
{
    /// <summary>Checked representation for compiler development and hostile interop diagnostics.</summary>
    Diagnostic = 0,

    /// <summary>Checked representation with symbolic generated identifiers.</summary>
    Symbolic = 1,

    /// <summary>
    /// Production representation: compiler-created values are trusted inside generated code;
    /// nominal validation remains available at explicit external boundaries.
    /// </summary>
    Production = 2,
}

/// <summary>Execution environment selected explicitly by the JavaScript host.</summary>
public enum JavaScriptRuntimeTarget
{
    Node = 0,
    Browser = 1,
}

/// <summary>Immutable options for JavaScript emission.</summary>
public sealed record JavaScriptEmissionOptions
{
    public JavaScriptEmissionProfile Profile { get; init; } = JavaScriptEmissionProfile.Diagnostic;
    public JavaScriptRuntimeTarget RuntimeTarget { get; init; } = JavaScriptRuntimeTarget.Node;
    public bool EmitModuleFactories { get; init; }
    public bool EmitNodeInterop { get; init; }
    public bool UseNugetWorker { get; init; }
    public bool EmitModuleInitializers { get; init; } = true;
    internal bool CaptureProjectSections { get; init; }
    internal IReadOnlySet<string> NodeArraySnapshotCandidates { get; init; } = new HashSet<string>(StringComparer.Ordinal);
    /// <summary>A host-written module path, relative to the project output directory.</summary>
    public string? ProjectEntryOutputPath { get; init; }
    public IReadOnlySet<string> BoundaryFunctionNames { get; init; } = new HashSet<string>(StringComparer.Ordinal);
    /// <summary>The complete exports of a lexically scoped module. Null leaves standalone functions callable by the host.</summary>
    public IReadOnlySet<string>? KnownModuleExports { get; init; }
    public IReadOnlyDictionary<string, string> RemoteOperationRoutes { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    public string BridgeBaseUrlBinding { get; init; } = "__copelandBridgeBaseUrl";

    /// <summary>
    /// Omits only backend-registered compiler-generated definitions that are
    /// unreachable from semantic emission roots. MIR validation always runs first.
    /// </summary>
    public bool EnableGeneratedDefinitionReachability { get; init; } = true;
}
