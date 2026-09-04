using System.Text.Json.Serialization;

namespace TaxiStandOrganizer.ReleaseEvidence;

public sealed class EvidenceException : Exception
{
    public EvidenceException(string message)
        : base(message)
    {
    }
}

public sealed record CommandSpec(
    string FileName,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    TimeSpan Timeout);

public sealed record CommandResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    DateTimeOffset StartedUtc,
    DateTimeOffset EndedUtc);

public interface ICommandRunner
{
    CommandResult Run(CommandSpec command);
}

public interface IHostEnvironment
{
    bool IsWindows { get; }

    string? GetUserEnvironmentVariable(string name);

    string? UserProfileDirectory { get; }
}

public sealed class SourceState
{
    public string Commit { get; set; } = string.Empty;

    public string Tree { get; set; } = string.Empty;

    public string ObjectFormat { get; set; } = string.Empty;

    public string Ref { get; set; } = string.Empty;

    public string Upstream { get; set; } = string.Empty;

    public string RemoteFingerprint { get; set; } = string.Empty;

    public bool Clean { get; set; }

    public string DirtyStatusSha256 { get; set; } = string.Empty;

    public string StatusPorcelainV2Base64 { get; set; } = string.Empty;

    [JsonIgnore]
    public string RepositoryRoot { get; set; } = string.Empty;

    [JsonIgnore]
    public byte[] StatusPorcelainV2Bytes { get; set; } = [];

    [JsonIgnore]
    public List<string> IgnoredProjectFiles { get; set; } = [];

    [JsonIgnore]
    public List<string> IndexFlaggedFiles { get; set; } = [];
}

public sealed class ToolchainFileEvidence
{
    public string Name { get; set; } = string.Empty;

    public long Length { get; set; }

    public string Sha256 { get; set; } = string.Empty;

    [JsonIgnore]
    public string FullPath { get; set; } = string.Empty;
}

public sealed class ToolchainEvidence
{
    public string ToolPathFingerprint { get; set; } = string.Empty;

    public string OperatorAttestedVersion { get; set; } = string.Empty;

    public ToolchainFileEvidence ModProps { get; set; } = new();

    public ToolchainFileEvidence ModTargets { get; set; } = new();

    [JsonIgnore]
    public string FullPath { get; set; } = string.Empty;
}

public sealed class PreflightResult
{
    public SourceState Source { get; set; } = new();

    public ToolchainEvidence? Toolchain { get; set; }

    public bool ImportsValid { get; set; }

    public string ProjectTargetGameBuild { get; set; } = string.Empty;

    public string ProjectModVersion { get; set; } = string.Empty;

    public List<string> Errors { get; set; } = [];

    public bool Success => Errors.Count == 0;
}

public sealed class BuildCommandEvidence
{
    public string Name { get; set; } = string.Empty;

    public string Executable { get; set; } = string.Empty;

    public List<string> Arguments { get; set; } = [];

    public string WorkingDirectory { get; set; } = ".";

    public DateTimeOffset StartedUtc { get; set; }

    public DateTimeOffset EndedUtc { get; set; }

    public int ExitCode { get; set; }

    public string StandardOutputEvidenceId { get; set; } = string.Empty;

    public string StandardErrorEvidenceId { get; set; } = string.Empty;
}

public sealed class EvidenceFileRecord
{
    public string Id { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public long Length { get; set; }

    public string Sha256 { get; set; } = string.Empty;
}

public sealed class SourceEvidence
{
    public SourceState BeforeBuild { get; set; } = new();

    public SourceState AfterBuild { get; set; } = new();
}

public sealed class ProjectEvidence
{
    public string ProjectPath { get; set; } = string.Empty;

    public string ProjectSha256 { get; set; } = string.Empty;

    public string TargetGameBuild { get; set; } = string.Empty;

    public string ModVersion { get; set; } = string.Empty;

    public bool ExactUnconditionalImportsValidated { get; set; }
}

public sealed class EvidenceManifest
{
    public int SchemaVersion { get; set; } = 1;

    public string CandidateId { get; set; } = string.Empty;

    public string State { get; set; } = "built_unverified";

    public string PrivacyClassification { get; set; } = "private_sanitized_evidence";

    public DateTimeOffset CreatedUtc { get; set; }

    public SourceEvidence Source { get; set; } = new();

    public ToolchainEvidence Toolchain { get; set; } = new();

    public ProjectEvidence Project { get; set; } = new();

    public List<BuildCommandEvidence> Commands { get; set; } = [];

    public List<EvidenceFileRecord> Files { get; set; } = [];

    public string ArtifactSetSha256 { get; set; } = string.Empty;

    public string MatrixDefinitionSha256 { get; set; } = string.Empty;
}

public sealed class CaptureOptions
{
    public string RepositoryPath { get; set; } = string.Empty;

    public string OutputPath { get; set; } = string.Empty;

    public string GameBuild { get; set; } = string.Empty;

    public string ToolchainVersion { get; set; } = string.Empty;

    public List<string> ArtifactPaths { get; set; } = [];
}

public sealed class MatrixDefinition
{
    public int SchemaVersion { get; set; }

    public List<string> RequiredEvidenceRoles { get; set; } = [];

    public List<MatrixScenarioDefinition> Scenarios { get; set; } = [];
}

public sealed class MatrixScenarioDefinition
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool Required { get; set; }

    public List<string> RequiredVariants { get; set; } = [];

    public string ExpectedOutcome { get; set; } = string.Empty;

    public List<string> RequiredEvidenceRoles { get; set; } = [];
}

public sealed class MatrixResults
{
    public int SchemaVersion { get; set; }

    public MatrixCandidate Candidate { get; set; } = new();

    public string Tester { get; set; } = string.Empty;

    public string TestedUtc { get; set; } = string.Empty;

    public string SaveCopyId { get; set; } = string.Empty;

    public List<MatrixScenarioResult> Results { get; set; } = [];
}

public sealed class MatrixCandidate
{
    public string Commit { get; set; } = string.Empty;

    public string ArtifactSetSha256 { get; set; } = string.Empty;

    public string GameBuild { get; set; } = string.Empty;

    public string ToolchainVersion { get; set; } = string.Empty;
}

public sealed class MatrixScenarioResult
{
    public string Id { get; set; } = string.Empty;

    public string Status { get; set; } = "NotRun";

    public List<string> Variants { get; set; } = [];

    public List<string> EvidenceIds { get; set; } = [];

    public string Notes { get; set; } = string.Empty;
}

public sealed class GateResult
{
    public List<string> Errors { get; set; } = [];

    public bool Eligible => Errors.Count == 0;
}

public sealed class RuntimeIdentityEvidence
{
    public int SchemaVersion { get; set; }

    public string Commit { get; set; } = string.Empty;

    public string ArtifactSetSha256 { get; set; } = string.Empty;

    public string LoadedArtifactSha256 { get; set; } = string.Empty;

    public string GameBuild { get; set; } = string.Empty;

    public string ToolchainVersion { get; set; } = string.Empty;

    public string LoadedModVersion { get; set; } = string.Empty;

    public DateTimeOffset CapturedUtc { get; set; }
}
