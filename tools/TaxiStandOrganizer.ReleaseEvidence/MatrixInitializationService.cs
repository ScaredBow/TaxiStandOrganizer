using System.Text;
using System.Text.Json;

namespace TaxiStandOrganizer.ReleaseEvidence;

/// <summary>
/// Creates a private, deliberately incomplete acceptance-matrix document for
/// one verified candidate. Initialization never modifies the evidence bundle
/// and never overwrites an existing results path.
/// </summary>
public sealed class MatrixInitializationService
{
    private readonly VerifyService _verify = new();

    public MatrixResults Initialize(
        string bundlePath,
        string definitionPath,
        string outputPath)
    {
        EvidenceManifest manifest = _verify.Verify(bundlePath);

        var bundle = Path.GetFullPath(bundlePath);
        var definitionFile = Path.GetFullPath(definitionPath);
        var output = Path.GetFullPath(outputPath);
        PathSafety.RejectReparsePointsTo(definitionFile);
        PathSafety.RejectReparsePointsTo(output);

        if (!File.Exists(definitionFile))
        {
            throw new EvidenceException("The source-controlled matrix definition is missing.");
        }

        if (File.Exists(output) || Directory.Exists(output))
        {
            throw new EvidenceException("The matrix output path already exists; private results are never overwritten.");
        }

        if (PathSafety.IsWithin(output, bundle))
        {
            throw new EvidenceException("The private matrix output must be created outside the evidence bundle.");
        }

        var outputDirectory = Path.GetDirectoryName(output)
            ?? throw new EvidenceException("The matrix output path has no parent directory.");
        if (!Directory.Exists(outputDirectory))
        {
            throw new EvidenceException("The matrix output parent directory must already exist.");
        }

        PathSafety.RejectReparsePointsTo(outputDirectory);

        var definitionHashBefore = Hashing.Sha256File(definitionFile);
        if (!string.Equals(
                definitionHashBefore,
                manifest.MatrixDefinitionSha256,
                StringComparison.Ordinal))
        {
            throw new EvidenceException(
                "The matrix definition does not match the definition captured with the candidate.");
        }

        MatrixDefinition definition = JsonFiles.Read<MatrixDefinition>(definitionFile);
        var definitionHashAfter = Hashing.Sha256File(definitionFile);
        if (!string.Equals(definitionHashBefore, definitionHashAfter, StringComparison.Ordinal))
        {
            throw new EvidenceException("The matrix definition changed while it was being initialized.");
        }

        ValidateDefinition(definition);

        var results = new MatrixResults
        {
            SchemaVersion = 1,
            Candidate = new MatrixCandidate
            {
                Commit = manifest.Source.BeforeBuild.Commit,
                ArtifactSetSha256 = manifest.ArtifactSetSha256,
                GameBuild = manifest.Project.TargetGameBuild,
                ToolchainVersion = manifest.Toolchain.OperatorAttestedVersion,
            },
            Tester = string.Empty,
            TestedUtc = string.Empty,
            SaveCopyId = string.Empty,
            Results = definition.Scenarios.Select(scenario => new MatrixScenarioResult
            {
                Id = scenario.Id,
                Status = "NotRun",
                Variants = [.. scenario.RequiredVariants],
                EvidenceIds = [],
                Notes = string.Empty,
            }).ToList(),
        };

        WriteNew(output, results);
        return results;
    }

    private static void ValidateDefinition(MatrixDefinition definition)
    {
        string[] expectedRoles =
        [
            "RuntimeIdentity",
            "PlayerLog",
            "ModdingLog",
            "FerryTerminalMetrics",
            "TrainTerminusMetrics",
            "PerformanceMetrics",
        ];
        List<string>? roles = definition.RequiredEvidenceRoles;
        List<MatrixScenarioDefinition>? scenarios = definition.Scenarios;
        if (definition.SchemaVersion != 1
            || roles is null
            || scenarios is null
            || !roles.SequenceEqual(expectedRoles, StringComparer.Ordinal)
            || scenarios.Count != 31
            || !scenarios.Select(scenario => scenario?.Id).SequenceEqual(
                Enumerable.Range(1, 31).Select(number => $"TSO-{number:D3}"),
                StringComparer.Ordinal))
        {
            throw new EvidenceException(
                "The version-1 matrix definition must contain the exact 31 ordered scenarios and evidence roles.");
        }

        foreach (MatrixScenarioDefinition? scenario in scenarios)
        {
            if (scenario is null
                || !scenario.Required
                || string.IsNullOrWhiteSpace(scenario.Id)
                || string.IsNullOrWhiteSpace(scenario.Name)
                || string.IsNullOrWhiteSpace(scenario.ExpectedOutcome)
                || scenario.RequiredVariants is null
                || scenario.RequiredVariants.Count == 0
                || scenario.RequiredVariants.Any(variant => !PathSafety.IsSafeLabel(variant, 64))
                || scenario.RequiredVariants.Count
                    != scenario.RequiredVariants.Distinct(StringComparer.Ordinal).Count()
                || scenario.RequiredEvidenceRoles is null
                || scenario.RequiredEvidenceRoles.Count == 0
                || scenario.RequiredEvidenceRoles.Any(string.IsNullOrWhiteSpace)
                || scenario.RequiredEvidenceRoles.Count
                    != scenario.RequiredEvidenceRoles.Distinct(StringComparer.Ordinal).Count()
                || !scenario.RequiredEvidenceRoles.Contains("RuntimeIdentity", StringComparer.Ordinal)
                || !scenario.RequiredEvidenceRoles.Contains("PlayerLog", StringComparer.Ordinal)
                || scenario.RequiredEvidenceRoles.Any(role => !roles.Contains(role, StringComparer.Ordinal)))
            {
                throw new EvidenceException(
                    "The matrix definition contains an incomplete or internally inconsistent scenario.");
            }
        }
    }

    private static void WriteNew(string outputPath, MatrixResults results)
    {
        var content = JsonSerializer.Serialize(results, JsonFiles.Options) + Environment.NewLine;
        var bytes = new UTF8Encoding(
            encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true).GetBytes(content);
        try
        {
            using var stream = new FileStream(
                outputPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 64 * 1024,
                FileOptions.WriteThrough);
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        catch (IOException) when (File.Exists(outputPath) || Directory.Exists(outputPath))
        {
            throw new EvidenceException(
                "The matrix output path already exists; private results are never overwritten.");
        }
    }
}
