namespace TaxiStandOrganizer.ReleaseEvidence;

using System.Globalization;

public sealed class GateService
{
    private readonly VerifyService _verify = new();

    public GateResult Evaluate(string bundlePath, string definitionPath, string resultsPath)
    {
        var gate = new GateResult();
        EvidenceManifest manifest;
        try
        {
            manifest = _verify.Verify(bundlePath);
        }
        catch (Exception exception) when (exception is EvidenceException
                                          or IOException
                                          or UnauthorizedAccessException
                                          or ArgumentException)
        {
            gate.Errors.Add(exception is EvidenceException
                ? exception.Message
                : "The evidence bundle could not be inspected safely.");
            return gate;
        }

        try
        {
            if (!File.Exists(definitionPath) || !File.Exists(resultsPath))
            {
                gate.Errors.Add("The structured matrix definition or results file is missing.");
                return gate;
            }

            PathSafety.RejectReparsePointsTo(definitionPath);
            PathSafety.RejectReparsePointsTo(resultsPath);
            AttachmentPrivacy.Validate("MatrixResults", resultsPath);
            if (!string.Equals(
                    Hashing.Sha256File(definitionPath),
                    manifest.MatrixDefinitionSha256,
                    StringComparison.Ordinal))
            {
                gate.Errors.Add("The matrix definition does not match the definition captured with the candidate.");
                return gate;
            }
        }
        catch (Exception exception) when (exception is IOException
                                          or UnauthorizedAccessException
                                          or ArgumentException
                                          or EvidenceException)
        {
            gate.Errors.Add("The structured matrix files could not be inspected safely.");
            return gate;
        }

        MatrixDefinition definition;
        MatrixResults results;
        try
        {
            definition = JsonFiles.Read<MatrixDefinition>(definitionPath);
            results = JsonFiles.Read<MatrixResults>(resultsPath);
        }
        catch (EvidenceException exception)
        {
            gate.Errors.Add(exception.Message);
            return gate;
        }

        if (definition.RequiredEvidenceRoles is null
            || definition.Scenarios is null
            || definition.Scenarios.Any(scenario => scenario is null
                || scenario.RequiredVariants is null
                || scenario.RequiredEvidenceRoles is null)
            || results.Candidate is null
            || results.Results is null
            || results.Results.Any(result => result is null
                || result.Variants is null
                || result.EvidenceIds is null))
        {
            gate.Errors.Add("The structured matrix contains null or missing required collections.");
            return gate;
        }

        if (definition.SchemaVersion != 1 || results.SchemaVersion != 1)
        {
            gate.Errors.Add("Only acceptance-matrix schema version 1 is accepted.");
        }

        string[] expectedRoles =
        [
            "RuntimeIdentity",
            "PlayerLog",
            "ModdingLog",
            "FerryTerminalMetrics",
            "TrainTerminusMetrics",
            "PerformanceMetrics",
        ];
        if (!definition.RequiredEvidenceRoles.SequenceEqual(expectedRoles, StringComparer.Ordinal)
            || definition.Scenarios.Count != 31
            || definition.Scenarios.Any(scenario => !scenario.Required)
            || !definition.Scenarios.Select(scenario => scenario.Id).SequenceEqual(
                Enumerable.Range(1, 31).Select(number => $"TSO-{number:D3}"),
                StringComparer.Ordinal))
        {
            gate.Errors.Add("The version-1 matrix must contain the exact 31 required ordered scenarios and evidence roles.");
        }

        if (results.Results.Count != 31)
        {
            gate.Errors.Add("Matrix results must contain exactly 31 scenario records.");
        }

        ValidateCandidate(manifest, results, gate.Errors);
        ValidateTestIdentity(manifest, results, gate.Errors);
        ValidateEvidenceRoles(manifest, definition, gate.Errors);
        ValidateMatrixAttachment(resultsPath, manifest, gate.Errors);
        ValidateRuntimeIdentity(bundlePath, manifest, gate.Errors);
        ValidateScenarios(manifest, definition, results, gate.Errors);
        return gate;
    }

    private static void ValidateCandidate(
        EvidenceManifest manifest,
        MatrixResults results,
        List<string> errors)
    {
        if (!string.Equals(results.Candidate.Commit, manifest.Source.BeforeBuild.Commit, StringComparison.Ordinal))
        {
            errors.Add("Matrix results do not identify the exact captured source commit.");
        }

        if (!string.Equals(results.Candidate.ArtifactSetSha256, manifest.ArtifactSetSha256, StringComparison.Ordinal))
        {
            errors.Add("Matrix results do not identify the exact captured artifact set.");
        }

        if (!string.Equals(results.Candidate.GameBuild, manifest.Project.TargetGameBuild, StringComparison.Ordinal))
        {
            errors.Add("Matrix results game build does not match the captured candidate.");
        }

        if (!string.Equals(
                results.Candidate.ToolchainVersion,
                manifest.Toolchain.OperatorAttestedVersion,
                StringComparison.Ordinal))
        {
            errors.Add("Matrix results toolchain version does not match the captured candidate.");
        }
    }

    private static void ValidateTestIdentity(
        EvidenceManifest manifest,
        MatrixResults results,
        List<string> errors)
    {
        if (!PathSafety.IsSafeLabel(results.Tester)
            || !PathSafety.IsSafeLabel(results.SaveCopyId)
            || !DateTimeOffset.TryParseExact(
                results.TestedUtc,
                "O",
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var testedUtc)
            || testedUtc.Offset != TimeSpan.Zero
            || testedUtc < manifest.CreatedUtc
            || testedUtc > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            errors.Add("Matrix tester, UTC round-trip testedUtc, and non-path save-copy identifier are required.");
        }

        if (!string.IsNullOrEmpty(results.SaveCopyId)
            && (Path.IsPathRooted(results.SaveCopyId)
                || results.SaveCopyId.Contains('/')
                || results.SaveCopyId.Contains('\\')))
        {
            errors.Add("The matrix save-copy identifier must not disclose or encode a filesystem path.");
        }
    }

    private static void ValidateEvidenceRoles(
        EvidenceManifest manifest,
        MatrixDefinition definition,
        List<string> errors)
    {
        var roles = manifest.Files.Select(file => file.Role).ToHashSet(StringComparer.Ordinal);
        foreach (var requiredRole in definition.RequiredEvidenceRoles.Distinct(StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(requiredRole))
            {
                errors.Add("Required evidence roles must not be empty.");
                continue;
            }

            if (!roles.Contains(requiredRole))
            {
                errors.Add($"Required evidence role is missing: {requiredRole}.");
            }
        }
    }

    private static void ValidateRuntimeIdentity(
        string bundlePath,
        EvidenceManifest manifest,
        List<string> errors)
    {
        List<EvidenceFileRecord> identities = manifest.Files
            .Where(file => file.Role == "RuntimeIdentity")
            .ToList();
        if (identities.Count != 1)
        {
            errors.Add("Exactly one structured RuntimeIdentity attachment is required.");
            return;
        }

        RuntimeIdentityEvidence identity;
        try
        {
            identity = JsonFiles.Read<RuntimeIdentityEvidence>(
                EvidenceBundle.ResolveBundlePath(bundlePath, identities[0].Path));
        }
        catch (EvidenceException exception)
        {
            errors.Add(exception.Message);
            return;
        }

        if (identity.SchemaVersion != 1
            || !string.Equals(identity.Commit, manifest.Source.BeforeBuild.Commit, StringComparison.Ordinal)
            || !string.Equals(identity.ArtifactSetSha256, manifest.ArtifactSetSha256, StringComparison.Ordinal)
            || !manifest.Files.Any(file => file.Role == "CandidateArtifact"
                && string.Equals(file.Sha256, identity.LoadedArtifactSha256, StringComparison.Ordinal))
            || !string.Equals(identity.GameBuild, manifest.Project.TargetGameBuild, StringComparison.Ordinal)
            || !string.Equals(
                identity.ToolchainVersion,
                manifest.Toolchain.OperatorAttestedVersion,
                StringComparison.Ordinal)
            || !string.Equals(identity.LoadedModVersion, manifest.Project.ModVersion, StringComparison.Ordinal)
            || identity.CapturedUtc.Offset != TimeSpan.Zero
            || identity.CapturedUtc < manifest.CreatedUtc
            || identity.CapturedUtc > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            errors.Add("RuntimeIdentity does not bind the loaded mod to this exact candidate, game, and toolchain.");
        }
    }

    private static void ValidateMatrixAttachment(
        string resultsPath,
        EvidenceManifest manifest,
        List<string> errors)
    {
        try
        {
            List<EvidenceFileRecord> matrices = manifest.Files
                .Where(file => file.Role == "MatrixResults")
                .ToList();
            if (matrices.Count != 1
                || !string.Equals(matrices[0].Id, "acceptance-matrix-results", StringComparison.Ordinal)
                || matrices[0].Length != new FileInfo(resultsPath).Length
                || !string.Equals(
                    matrices[0].Sha256,
                    Hashing.Sha256File(resultsPath),
                    StringComparison.Ordinal))
            {
                errors.Add("The evaluated matrix must exactly match the single hashed MatrixResults bundle attachment.");
            }
        }
        catch (Exception exception) when (exception is IOException
                                          or UnauthorizedAccessException
                                          or ArgumentException)
        {
            errors.Add("The evaluated matrix attachment could not be compared safely.");
        }
    }

    private static void ValidateScenarios(
        EvidenceManifest manifest,
        MatrixDefinition definition,
        MatrixResults results,
        List<string> errors)
    {
        var definitions = new Dictionary<string, MatrixScenarioDefinition>(StringComparer.Ordinal);
        foreach (var scenario in definition.Scenarios)
        {
            if (string.IsNullOrWhiteSpace(scenario.Id)
                || string.IsNullOrWhiteSpace(scenario.Name)
                || string.IsNullOrWhiteSpace(scenario.ExpectedOutcome)
                || scenario.RequiredVariants.Count == 0
                || scenario.RequiredVariants.Any(string.IsNullOrWhiteSpace)
                || scenario.RequiredVariants.Count
                    != scenario.RequiredVariants.Distinct(StringComparer.Ordinal).Count()
                || scenario.RequiredEvidenceRoles.Count == 0
                || scenario.RequiredEvidenceRoles.Any(string.IsNullOrWhiteSpace)
                || scenario.RequiredEvidenceRoles.Count
                    != scenario.RequiredEvidenceRoles.Distinct(StringComparer.Ordinal).Count()
                || !scenario.RequiredEvidenceRoles.Contains("RuntimeIdentity", StringComparer.Ordinal)
                || !scenario.RequiredEvidenceRoles.Contains("PlayerLog", StringComparer.Ordinal)
                || scenario.RequiredEvidenceRoles.Any(role =>
                    !definition.RequiredEvidenceRoles.Contains(role, StringComparer.Ordinal)))
            {
                errors.Add("Matrix definition contains an incomplete or internally inconsistent scenario.");
                continue;
            }

            if (!definitions.TryAdd(scenario.Id, scenario))
            {
                errors.Add("Matrix definition contains a duplicate scenario ID.");
            }
        }

        var actual = new Dictionary<string, MatrixScenarioResult>(StringComparer.Ordinal);
        foreach (var result in results.Results)
        {
            if (string.IsNullOrWhiteSpace(result.Id) || !actual.TryAdd(result.Id, result))
            {
                errors.Add("Matrix results contain an empty or duplicate scenario ID.");
            }
            else if (!definitions.ContainsKey(result.Id))
            {
                errors.Add($"Matrix results contain unknown scenario ID {result.Id}.");
            }

            if (result.Variants.Count != result.Variants.Distinct(StringComparer.Ordinal).Count()
                || result.EvidenceIds.Count != result.EvidenceIds.Distinct(StringComparer.Ordinal).Count()
                || result.Variants.Any(variant => !PathSafety.IsSafeLabel(variant, 64))
                || result.EvidenceIds.Any(evidenceId => !IsSafeEvidenceId(evidenceId)))
            {
                errors.Add($"Matrix result {result.Id} contains duplicate variants or evidence IDs.");
            }
        }

        var evidenceIds = manifest.Files.Select(file => file.Id).ToHashSet(StringComparer.Ordinal);
        var evidenceById = manifest.Files.ToDictionary(file => file.Id, StringComparer.Ordinal);
        foreach (var scenario in definitions.Values.Where(scenario => scenario.Required))
        {
            if (!actual.TryGetValue(scenario.Id, out var result))
            {
                errors.Add($"Required scenario {scenario.Id} is missing.");
                continue;
            }

            if (!string.Equals(result.Status, "Pass", StringComparison.Ordinal))
            {
                errors.Add($"Required scenario {scenario.Id} is not Pass.");
            }

            var variants = result.Variants.ToHashSet(StringComparer.Ordinal);
            if (!variants.SetEquals(scenario.RequiredVariants))
            {
                errors.Add($"Required scenario {scenario.Id} does not contain its exact required variant set.");
            }

            if (result.EvidenceIds.Count == 0
                || string.IsNullOrWhiteSpace(result.Notes)
                || result.Notes.Length > 4096)
            {
                errors.Add($"Required scenario {scenario.Id} needs evidence references and a written observation.");
            }

            foreach (var evidenceId in result.EvidenceIds)
            {
                if (!evidenceIds.Contains(evidenceId))
                {
                    errors.Add($"Required scenario {scenario.Id} references unknown evidence ID {evidenceId}.");
                }
                else if (IsStructuralEvidenceRole(evidenceById[evidenceId].Role))
                {
                    errors.Add(
                        $"Required scenario {scenario.Id} references structural build evidence instead of runtime evidence.");
                }
            }

            var referencedFiles = result.EvidenceIds
                .Where(evidenceId => IsSafeEvidenceId(evidenceId)
                    && evidenceById.ContainsKey(evidenceId))
                .Select(id => evidenceById[id])
                .ToList();
            foreach (string requiredRole in scenario.RequiredEvidenceRoles)
            {
                var roleFiles = referencedFiles
                    .Where(file => string.Equals(file.Role, requiredRole, StringComparison.Ordinal))
                    .ToList();
                if (roleFiles.Count == 0)
                {
                    errors.Add(
                        $"Required scenario {scenario.Id} does not reference required evidence role {requiredRole}.");
                }
                else if (requiredRole != "RuntimeIdentity"
                         && !roleFiles.Any(file => file.Id.StartsWith(
                             $"{scenario.Id}-",
                             StringComparison.Ordinal)))
                {
                    errors.Add(
                        $"Required scenario {scenario.Id} must reference scenario-specific {requiredRole} evidence.");
                }
            }
        }

        if (actual.Count != definitions.Count)
        {
            errors.Add("Matrix results must contain each defined scenario exactly once and no extras.");
        }
    }

    private static bool IsStructuralEvidenceRole(string role)
    {
        return role is "CandidateArtifact"
            or "BuildStdout"
            or "BuildStderr"
            or "SourceStatus"
            or "MatrixResults";
    }

    private static bool IsSafeEvidenceId(string? value)
    {
        return value is not null
            && value.Length is > 0 and <= 64
            && char.IsLetterOrDigit(value[0])
            && value.All(character => char.IsLetterOrDigit(character)
                || character is '.' or '_' or '-');
    }
}
