using System.Text;
using TaxiStandOrganizer.ReleaseEvidence;

var tests = new (string Name, Action Body)[]
{
    ("preflight captures exact clean Git and toolchain state", PreflightCapturesCleanState),
    ("preflight rejects an untracked dirty file", PreflightRejectsDirtyRepository),
    ("preflight rejects conditional imports", PreflightRejectsConditionalImports),
    ("preflight rejects imports under a conditional parent", PreflightRejectsConditionalImportParent),
    ("preflight rejects a missing toolchain target", PreflightRejectsMissingTarget),
    ("preflight rejects an ignored hidden project input", PreflightRejectsIgnoredProjectInput),
    ("preflight rejects assume-unchanged source", PreflightRejectsAssumeUnchangedSource),
    ("capture rejects a mismatched declared game build", CaptureRejectsMismatchedGameBuild),
    ("capture uses fixed commands and creates a verifiable private manifest", CaptureUsesFixedCommands),
    ("capture rejects dirty source before invoking dotnet", CaptureRejectsDirtySource),
    ("capture rejects a pre-existing unrelated artifact", CaptureRejectsPreexistingArtifact),
    ("capture rejects an artifact created by clean", CaptureRejectsCleanCreatedArtifact),
    ("capture rejects prohibited game artifacts", CaptureRejectsProhibitedArtifact),
    ("capture rejects a toolchain mutation during build", CaptureRejectsToolchainMutation),
    ("capture rejects a source mutation during build", CaptureRejectsSourceMutation),
    ("verify detects artifact tampering", VerifyDetectsArtifactTampering),
    ("verify detects an unmanifested file", VerifyDetectsUnexpectedFile),
    ("verify rejects self-consistent manifests without commands or artifacts", VerifyRejectsSelfConsistentMissingBuildProof),
    ("verify rejects a nested symbolic link", VerifyRejectsNestedSymbolicLink),
    ("attachments reject private paths and access tokens", AttachRejectsPrivatePathsAndTokens),
    ("structured JSON reads enforce size limits", StructuredJsonRejectsOversizedInput),
    ("the source-controlled matrix is stable and initially NotRun", MatrixTemplateIsStableAndIncomplete),
    ("matrix initialization binds an exact verified candidate", MatrixInitializationBindsCandidate),
    ("matrix initialization refuses mismatched or existing outputs", MatrixInitializationRejectsMismatchedOrExistingOutput),
    ("matrix initialization rejects bundle and path boundary violations", MatrixInitializationRejectsBundleAndPathViolations),
    ("gate blocks the source-controlled NotRun matrix", GateBlocksIncompleteMatrix),
    ("gate rejects structural build evidence cited as runtime evidence", GateRejectsStructuralEvidenceAsRuntime),
    ("gate rejects a mismatched runtime identity", GateRejectsRuntimeIdentityMismatch),
    ("gate emits eligibility only for a complete bound matrix", GateAcceptsCompleteBoundMatrix),
    ("SHA-256 implementation matches a known vector", HashMatchesKnownVector),
    ("CLI option validation rejects arbitrary build properties", CliRejectsUnknownOption),
};

var failures = 0;
foreach (var test in tests)
{
    try
    {
        test.Body();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception.Message}");
    }
}

Console.WriteLine($"{tests.Length - failures}/{tests.Length} release-evidence tests passed.");
return failures == 0 ? 0 : 1;

static void PreflightCapturesCleanState()
{
    using var workspace = new TestWorkspace();
    var result = workspace.CreatePreflight().Run(workspace.RepositoryPath, "official-test-toolchain");
    Assert.True(result.Success, string.Join(" ", result.Errors));
    Assert.True(result.Source.Clean, "Repository should be clean.");
    Assert.Equal(workspace.Git("rev-parse", "HEAD").Trim(), result.Source.Commit);
    Assert.Equal(workspace.Git("rev-parse", "HEAD^{tree}").Trim(), result.Source.Tree);
    Assert.True(result.ImportsValid, "Exact imports should validate.");
    Assert.True(result.Toolchain is not null, "Toolchain evidence should be captured.");
    Assert.Equal(64, result.Toolchain!.ModProps.Sha256.Length);
    var status = Encoding.UTF8.GetString(Convert.FromBase64String(result.Source.StatusPorcelainV2Base64));
    Assert.Equal(string.Empty, status);
}

static void PreflightRejectsDirtyRepository()
{
    using var workspace = new TestWorkspace();
    File.WriteAllText(Path.Combine(workspace.RepositoryPath, "untracked.txt"), "dirty");
    var result = workspace.CreatePreflight().Run(workspace.RepositoryPath);
    Assert.False(result.Success, "Dirty source must block preflight.");
    Assert.Contains("repository is dirty", string.Join(" ", result.Errors));
}

static void PreflightRejectsConditionalImports()
{
    var project = TestWorkspace.ValidProject.Replace(
        "<Import Project=\"$([System.Environment]::GetEnvironmentVariable('CSII_TOOLPATH', 'EnvironmentVariableTarget.User'))\\Mod.props\" />",
        "<Import Project=\"$([System.Environment]::GetEnvironmentVariable('CSII_TOOLPATH', 'EnvironmentVariableTarget.User'))\\Mod.props\" Condition=\"Exists('x')\" />",
        StringComparison.Ordinal);
    using var workspace = new TestWorkspace(project);
    var result = workspace.CreatePreflight().Run(workspace.RepositoryPath);
    Assert.False(result.Success, "Conditional imports must block preflight.");
    Assert.Contains("unconditional", string.Join(" ", result.Errors));
}

static void PreflightRejectsConditionalImportParent()
{
    var project = TestWorkspace.ValidProject.Replace(
        "<Import Project=\"$([System.Environment]::GetEnvironmentVariable('CSII_TOOLPATH', 'EnvironmentVariableTarget.User'))\\Mod.props\" />",
        "<ImportGroup Condition=\"'$(Configuration)' == 'Release'\"><Import Project=\"$([System.Environment]::GetEnvironmentVariable('CSII_TOOLPATH', 'EnvironmentVariableTarget.User'))\\Mod.props\" /></ImportGroup>",
        StringComparison.Ordinal);
    using var workspace = new TestWorkspace(project);
    var result = workspace.CreatePreflight().Run(workspace.RepositoryPath);
    Assert.False(result.Success, "Conditionally nested imports must block preflight.");
    Assert.Contains("unconditional", string.Join(" ", result.Errors));
}

static void PreflightRejectsMissingTarget()
{
    using var workspace = new TestWorkspace();
    File.Delete(Path.Combine(workspace.ToolchainPath, "Mod.targets"));
    var result = workspace.CreatePreflight().Run(workspace.RepositoryPath);
    Assert.False(result.Success, "A missing Mod.targets must block preflight.");
    Assert.Contains("Mod.targets is missing", string.Join(" ", result.Errors));
}

static void PreflightRejectsIgnoredProjectInput()
{
    using var workspace = new TestWorkspace();
    File.WriteAllText(
        Path.Combine(workspace.RepositoryPath, "src", "TaxiStandOrganizer", "injected.hidden.cs"),
        "// ignored but build-affecting");
    var result = workspace.CreatePreflight().Run(workspace.RepositoryPath);
    Assert.False(result.Success, "Ignored project inputs must block preflight.");
    Assert.Contains("hidden build inputs", string.Join(" ", result.Errors));
}

static void PreflightRejectsAssumeUnchangedSource()
{
    using var workspace = new TestWorkspace();
    var relativeProjectPath = PreflightService.ProjectRelativePath;
    workspace.Git("update-index", "--assume-unchanged", relativeProjectPath);
    File.AppendAllText(
        Path.Combine(
            workspace.RepositoryPath,
            relativeProjectPath.Replace('/', Path.DirectorySeparatorChar)),
        "<!-- concealed worktree change -->");

    var result = workspace.CreatePreflight().Run(workspace.RepositoryPath);
    Assert.False(result.Success, "Nonstandard index flags must block exact-source preflight.");
    Assert.Contains("assume-unchanged", string.Join(" ", result.Errors));
}

static void CaptureRejectsMismatchedGameBuild()
{
    using var workspace = new TestWorkspace();
    var exception = Assert.Throws<EvidenceException>(() =>
        new CaptureService(workspace.Runner, workspace.Host).Capture(new CaptureOptions
        {
            RepositoryPath = workspace.RepositoryPath,
            OutputPath = workspace.BundlePath,
            GameBuild = "9.9.9f9",
            ToolchainVersion = "official-test-toolchain",
            ArtifactPaths = [workspace.ArtifactPath],
        }));
    Assert.Contains("does not exactly match", exception.Message);
    Assert.Equal(0, workspace.Runner.DotnetCalls.Count);
}

static void CaptureUsesFixedCommands()
{
    using var workspace = new TestWorkspace();
    var manifest = workspace.Capture();
    Assert.Equal(2, workspace.Runner.DotnetCalls.Count);
    Assert.SequenceEqual(
        new[]
        {
            "clean",
            PreflightService.ProjectRelativePath,
            "--configuration",
            "Release",
            "--nologo",
            "--verbosity",
            "normal",
        },
        workspace.Runner.DotnetCalls[0].Arguments);
    Assert.SequenceEqual(
        new[]
        {
            "build",
            PreflightService.ProjectRelativePath,
            "--configuration",
            "Release",
            "--no-incremental",
            "--warnaserror",
            "--nologo",
            "--verbosity",
            "normal",
        },
        workspace.Runner.DotnetCalls[1].Arguments);
    Assert.Equal("built_unverified", manifest.State);
    Assert.Equal(workspace.Git("rev-parse", "HEAD").Trim(), manifest.Source.BeforeBuild.Commit);
    Assert.Equal(manifest.Source.BeforeBuild.Commit, manifest.Source.AfterBuild.Commit);
    Assert.True(manifest.Source.BeforeBuild.Clean && manifest.Source.AfterBuild.Clean, "Both source captures must be clean.");
    new VerifyService().Verify(workspace.BundlePath);

    var serialized = File.ReadAllText(Path.Combine(workspace.BundlePath, EvidenceBundle.ManifestFileName));
    Assert.DoesNotContain(workspace.RootPath, serialized);
    Assert.DoesNotContain(workspace.ToolchainPath, serialized);
    var buildLog = File.ReadAllText(Path.Combine(workspace.BundlePath, "logs", "build.stdout.log"));
    Assert.True(
        buildLog.Contains("<REPOSITORY>", StringComparison.Ordinal),
        $"Expected repository redaction token in log: {buildLog}");
    Assert.Contains("<CSII_TOOLPATH>", buildLog);
    Assert.Contains("<EVIDENCE>", buildLog);
    Assert.DoesNotContain(workspace.RepositoryPath, buildLog);
    Assert.DoesNotContain(workspace.ToolchainPath, buildLog);
}

static void CaptureRejectsDirtySource()
{
    using var workspace = new TestWorkspace();
    File.WriteAllText(Path.Combine(workspace.RepositoryPath, "dirty.txt"), "dirty");
    Assert.Throws<EvidenceException>(() => workspace.Capture());
    Assert.Equal(0, workspace.Runner.DotnetCalls.Count);
}

static void CaptureRejectsPreexistingArtifact()
{
    using var workspace = new TestWorkspace();
    File.WriteAllText(workspace.ArtifactPath, "unrelated old artifact");
    var exception = Assert.Throws<EvidenceException>(() => workspace.Capture());
    Assert.Contains("must be absent", exception.Message);
    Assert.Equal(0, workspace.Runner.DotnetCalls.Count);
}

static void CaptureRejectsCleanCreatedArtifact()
{
    using var workspace = new TestWorkspace();
    workspace.Runner.OnDotnet = (number, _) =>
    {
        if (number == 1)
        {
            File.WriteAllBytes(workspace.ArtifactPath, [9, 8, 7]);
        }
    };

    var exception = Assert.Throws<EvidenceException>(() => workspace.Capture());
    Assert.Contains("must be absent", exception.Message);
    Assert.Equal(1, workspace.Runner.DotnetCalls.Count);
}

static void CaptureRejectsProhibitedArtifact()
{
    using var workspace = new TestWorkspace();
    workspace.Runner.ArtifactPath = Path.Combine(workspace.RootPath, "Game.dll");
    var exception = Assert.Throws<EvidenceException>(() =>
        new CaptureService(workspace.Runner, workspace.Host).Capture(new CaptureOptions
        {
            RepositoryPath = workspace.RepositoryPath,
            OutputPath = workspace.BundlePath,
            GameBuild = "1.6.0f1",
            ToolchainVersion = "official-test-toolchain",
            ArtifactPaths = [workspace.Runner.ArtifactPath],
        }));
    Assert.Contains("must not contain game assemblies", exception.Message);
}

static void CaptureRejectsToolchainMutation()
{
    using var workspace = new TestWorkspace();
    workspace.Runner.OnDotnet = (number, _) =>
    {
        if (number == 2)
        {
            File.AppendAllText(Path.Combine(workspace.ToolchainPath, "Mod.targets"), "<!-- changed -->");
        }
    };
    var exception = Assert.Throws<EvidenceException>(() => workspace.Capture());
    Assert.Contains("toolchain inputs changed", exception.Message);
}

static void CaptureRejectsSourceMutation()
{
    using var workspace = new TestWorkspace();
    workspace.Runner.OnDotnet = (number, _) =>
    {
        if (number == 2)
        {
            File.WriteAllText(Path.Combine(workspace.RepositoryPath, "changed-during-build.txt"), "changed");
        }
    };
    var exception = Assert.Throws<EvidenceException>(() => workspace.Capture());
    Assert.Contains("repository is dirty", exception.Message);
}

static void VerifyDetectsArtifactTampering()
{
    using var workspace = new TestWorkspace();
    var manifest = workspace.Capture();
    var artifact = manifest.Files.Single(file => file.Role == "CandidateArtifact");
    File.AppendAllText(EvidenceBundle.ResolveBundlePath(workspace.BundlePath, artifact.Path), "tampered");
    Assert.Throws<EvidenceException>(() => new VerifyService().Verify(workspace.BundlePath));
}

static void VerifyDetectsUnexpectedFile()
{
    using var workspace = new TestWorkspace();
    workspace.Capture();
    File.WriteAllText(Path.Combine(workspace.BundlePath, "unmanifested.txt"), "unexpected");
    var exception = Assert.Throws<EvidenceException>(() => new VerifyService().Verify(workspace.BundlePath));
    Assert.Contains("unmanifested", exception.Message);
}

static void VerifyRejectsSelfConsistentMissingBuildProof()
{
    using (var workspace = new TestWorkspace())
    {
        var manifest = workspace.Capture();
        manifest.Commands.Clear();
        EvidenceBundle.Write(workspace.BundlePath, manifest);

        var exception = Assert.Throws<EvidenceException>(() =>
            new VerifyService().Verify(workspace.BundlePath));
        Assert.Contains("two exact successful fixed build commands", exception.Message);
    }

    using (var workspace = new TestWorkspace())
    {
        var manifest = workspace.Capture();
        var artifacts = manifest.Files
            .Where(file => file.Role == "CandidateArtifact")
            .ToList();
        foreach (var artifact in artifacts)
        {
            File.Delete(EvidenceBundle.ResolveBundlePath(workspace.BundlePath, artifact.Path));
            manifest.Files.Remove(artifact);
        }

        EvidenceBundle.Write(workspace.BundlePath, manifest);
        var exception = Assert.Throws<EvidenceException>(() =>
            new VerifyService().Verify(workspace.BundlePath));
        Assert.Contains("no valid candidate artifact set", exception.Message);
    }
}

static void VerifyRejectsNestedSymbolicLink()
{
    if (OperatingSystem.IsWindows())
    {
        return;
    }

    using var workspace = new TestWorkspace();
    workspace.Capture();
    var outside = Path.Combine(workspace.RootPath, "outside-evidence");
    Directory.CreateDirectory(outside);
    File.WriteAllText(Path.Combine(outside, "unexpected.txt"), "outside bundle");
    var link = Path.Combine(workspace.BundlePath, "nested-link");
    try
    {
        Directory.CreateSymbolicLink(link, outside);
    }
    catch (Exception exception) when (exception is IOException
                                      or UnauthorizedAccessException
                                      or PlatformNotSupportedException)
    {
        return;
    }

    var rejected = Assert.Throws<EvidenceException>(() =>
        new VerifyService().Verify(workspace.BundlePath));
    Assert.Contains("symbolic links", rejected.Message);
}

static void AttachRejectsPrivatePathsAndTokens()
{
    using var workspace = new TestWorkspace();
    workspace.Capture();

    var privatePath = Path.Combine(workspace.RootPath, "private-path.log.txt");
    File.WriteAllText(
        privatePath,
        @"Loaded from C:\" + "Users" + @"\Alice\AppData\LocalLow\Colossal Order\Cities Skylines II");
    var pathException = Assert.Throws<EvidenceException>(() =>
        new AttachService().Attach(
            workspace.BundlePath,
            "private-path",
            "PlayerLog",
            privatePath));
    Assert.Contains("personal path or secret", pathException.Message);
    new VerifyService().Verify(workspace.BundlePath);

    var tokenPath = Path.Combine(workspace.RootPath, "private-token.log.txt");
    File.WriteAllText(tokenPath, $"authorization=github_pat_{new string('A', 32)}");
    var tokenException = Assert.Throws<EvidenceException>(() =>
        new AttachService().Attach(
            workspace.BundlePath,
            "private-token",
            "ModdingLog",
            tokenPath));
    Assert.Contains("personal path or secret", tokenException.Message);
    new VerifyService().Verify(workspace.BundlePath);

    var privateNamedSafeSource = Path.Combine(
        workspace.RootPath,
        string.Join('-', "private", "client", "player") + ".txt");
    File.WriteAllText(privateNamedSafeSource, "sanitized runtime observation");
    var manifest = new AttachService().Attach(
        workspace.BundlePath,
        "TSO-001-player-log",
        "PlayerLog",
        privateNamedSafeSource);
    var record = manifest.Files.Single(file => file.Id == "TSO-001-player-log");
    Assert.Equal("attachments/TSO-001-player-log.txt", record.Path);
    Assert.DoesNotContain(Path.GetFileName(privateNamedSafeSource), record.Path);
}

static void StructuredJsonRejectsOversizedInput()
{
    using var workspace = new TestWorkspace();
    var path = Path.Combine(workspace.RootPath, "oversized-runtime-identity.json");
    File.WriteAllText(path, new string('x', 64 * 1024 + 1));
    var exception = Assert.Throws<EvidenceException>(() =>
        JsonFiles.Read<RuntimeIdentityEvidence>(path));
    Assert.Contains("size limit", exception.Message);

    var bomPath = Path.Combine(workspace.RootPath, "bom-runtime-identity.json");
    var model = new RuntimeIdentityEvidence { SchemaVersion = 1 };
    JsonFiles.Write(bomPath, model);
    File.WriteAllBytes(bomPath, [0xEF, 0xBB, 0xBF, .. File.ReadAllBytes(bomPath)]);
    Assert.Equal(1, JsonFiles.Read<RuntimeIdentityEvidence>(bomPath).SchemaVersion);
}

static void MatrixTemplateIsStableAndIncomplete()
{
    var root = TestWorkspace.FindSourceRoot();
    var definition = JsonFiles.Read<MatrixDefinition>(Path.Combine(root, "evidence", "acceptance-matrix.definition.json"));
    var template = JsonFiles.Read<MatrixResults>(Path.Combine(root, "evidence", "acceptance-matrix.template.json"));
    Assert.SequenceEqual(
        new[]
        {
            "RuntimeIdentity",
            "PlayerLog",
            "ModdingLog",
            "FerryTerminalMetrics",
            "TrainTerminusMetrics",
            "PerformanceMetrics",
        },
        definition.RequiredEvidenceRoles);
    Assert.Equal(31, definition.Scenarios.Count);
    Assert.Equal(31, definition.Scenarios.Select(scenario => scenario.Id).Distinct(StringComparer.Ordinal).Count());
    Assert.True(
        definition.Scenarios.All(scenario => scenario.Required
            && !string.IsNullOrWhiteSpace(scenario.ExpectedOutcome)
            && scenario.RequiredEvidenceRoles.Contains("RuntimeIdentity", StringComparer.Ordinal)
            && scenario.RequiredEvidenceRoles.Contains("PlayerLog", StringComparer.Ordinal)),
        "Every matrix row must have an expected outcome and cite runtime identity plus a scenario PlayerLog.");

    var scenarios = definition.Scenarios.ToDictionary(scenario => scenario.Id, StringComparer.Ordinal);
    Assert.True(
        scenarios["TSO-005"].RequiredEvidenceRoles.Contains("FerryTerminalMetrics", StringComparer.Ordinal),
        "The Ferry Terminal row must require ferry metrics.");
    Assert.True(
        scenarios["TSO-006"].RequiredEvidenceRoles.Contains("TrainTerminusMetrics", StringComparer.Ordinal),
        "The Train Terminus row must require train metrics.");
    Assert.True(
        scenarios["TSO-025"].RequiredEvidenceRoles.Contains("PerformanceMetrics", StringComparer.Ordinal)
        && scenarios["TSO-030"].RequiredEvidenceRoles.Contains("PerformanceMetrics", StringComparer.Ordinal),
        "Speed and large-city rows must require performance metrics.");
    foreach (var id in new[]
             {
                 "TSO-001",
                 "TSO-009",
                 "TSO-010",
                 "TSO-016",
                 "TSO-018",
                 "TSO-020",
                 "TSO-021",
                 "TSO-022",
                 "TSO-024",
                 "TSO-031",
             })
    {
        Assert.True(
            scenarios[id].RequiredEvidenceRoles.Contains("ModdingLog", StringComparer.Ordinal),
            $"Diagnostic scenario {id} must require a ModdingLog.");
    }

    Assert.Equal(31, template.Results.Count);
    Assert.True(template.Results.All(result => result.Status == "NotRun"), "Every source-controlled result must begin NotRun.");
    Assert.SequenceEqual(
        definition.Scenarios.Select(scenario => scenario.Id),
        template.Results.Select(result => result.Id));

    var testingGuide = File.ReadAllText(Path.Combine(root, "docs", "TESTING.md"));
    var documentedPositions = definition.Scenarios
        .Select(scenario => testingGuide.IndexOf($"| {scenario.Id} |", StringComparison.Ordinal))
        .ToList();
    Assert.True(
        documentedPositions.All(position => position >= 0)
            && documentedPositions.SequenceEqual(documentedPositions.OrderBy(position => position))
            && definition.Scenarios.All(scenario =>
                testingGuide.IndexOf($"| {scenario.Id} |", StringComparison.Ordinal)
                    == testingGuide.LastIndexOf($"| {scenario.Id} |", StringComparison.Ordinal)),
        "TESTING.md must list every stable scenario ID once in definition order.");
}

static void MatrixInitializationBindsCandidate()
{
    using var workspace = new TestWorkspace();
    EvidenceManifest manifest = workspace.Capture();
    var definitionPath = Path.Combine(
        workspace.RepositoryPath,
        "evidence",
        "acceptance-matrix.definition.json");
    var outputPath = Path.Combine(workspace.RootPath, "private-not-run-matrix.json");
    MatrixResults initialized = new MatrixInitializationService().Initialize(
        workspace.BundlePath,
        definitionPath,
        outputPath);

    MatrixDefinition definition = JsonFiles.Read<MatrixDefinition>(definitionPath);
    MatrixResults persisted = JsonFiles.Read<MatrixResults>(outputPath);
    Assert.Equal(1, persisted.SchemaVersion);
    Assert.Equal(manifest.Source.BeforeBuild.Commit, persisted.Candidate.Commit);
    Assert.Equal(manifest.ArtifactSetSha256, persisted.Candidate.ArtifactSetSha256);
    Assert.Equal(manifest.Project.TargetGameBuild, persisted.Candidate.GameBuild);
    Assert.Equal(manifest.Toolchain.OperatorAttestedVersion, persisted.Candidate.ToolchainVersion);
    Assert.Equal(string.Empty, persisted.Tester);
    Assert.Equal(string.Empty, persisted.TestedUtc);
    Assert.Equal(string.Empty, persisted.SaveCopyId);
    Assert.SequenceEqual(definition.Scenarios.Select(scenario => scenario.Id), persisted.Results.Select(result => result.Id));
    Assert.Equal(definition.Scenarios.Count, persisted.Results.Select(result => result.Id).Distinct(StringComparer.Ordinal).Count());
    foreach ((MatrixScenarioDefinition scenario, MatrixScenarioResult result) in definition.Scenarios.Zip(persisted.Results))
    {
        Assert.Equal("NotRun", result.Status);
        Assert.SequenceEqual(scenario.RequiredVariants, result.Variants);
        Assert.Equal(0, result.EvidenceIds.Count);
        Assert.Equal(string.Empty, result.Notes);
    }

    Assert.Equal(initialized.Candidate.Commit, persisted.Candidate.Commit);
    new VerifyService().Verify(workspace.BundlePath);

    var cliOutput = Path.Combine(workspace.RootPath, "private-not-run-matrix-cli.json");
    var command = CaptureConsole(() => ProgramEntry.Run(
    [
        "init-matrix",
        "--bundle",
        workspace.BundlePath,
        "--definition",
        definitionPath,
        "--output",
        cliOutput,
    ]));
    Assert.Equal(0, command.ExitCode);
    Assert.Equal("initialized_not_run_matrix", command.StandardOutput.Trim());
    Assert.Equal(string.Empty, command.StandardError.Trim());
    Assert.True(File.Exists(cliOutput), "The CLI should create the requested private matrix skeleton.");
}

static void MatrixInitializationRejectsMismatchedOrExistingOutput()
{
    using var workspace = new TestWorkspace();
    workspace.Capture();
    var definitionPath = Path.Combine(
        workspace.RepositoryPath,
        "evidence",
        "acceptance-matrix.definition.json");
    var changedDefinition = Path.Combine(workspace.RootPath, "changed-definition.json");
    File.Copy(definitionPath, changedDefinition);
    File.AppendAllText(changedDefinition, Environment.NewLine);
    var mismatchOutput = Path.Combine(workspace.RootPath, "mismatch-output.json");
    var mismatch = Assert.Throws<EvidenceException>(() =>
        new MatrixInitializationService().Initialize(
            workspace.BundlePath,
            changedDefinition,
            mismatchOutput));
    Assert.Contains("does not match", mismatch.Message);
    Assert.False(File.Exists(mismatchOutput), "A mismatched definition must not create output.");

    var existingOutput = Path.Combine(workspace.RootPath, "existing-output.json");
    File.WriteAllText(existingOutput, "do not overwrite");
    var existing = Assert.Throws<EvidenceException>(() =>
        new MatrixInitializationService().Initialize(
            workspace.BundlePath,
            definitionPath,
            existingOutput));
    Assert.Contains("already exists", existing.Message);
    Assert.Equal("do not overwrite", File.ReadAllText(existingOutput));

    using var invalidWorkspace = new TestWorkspace();
    var invalidDefinitionPath = Path.Combine(
        invalidWorkspace.RepositoryPath,
        "evidence",
        "acceptance-matrix.definition.json");
    MatrixDefinition invalidDefinition = JsonFiles.Read<MatrixDefinition>(invalidDefinitionPath);
    invalidDefinition.Scenarios[1].Id = invalidDefinition.Scenarios[0].Id;
    JsonFiles.Write(invalidDefinitionPath, invalidDefinition);
    invalidWorkspace.Git("add", "evidence/acceptance-matrix.definition.json");
    invalidWorkspace.Git("commit", "-m", "invalid matrix fixture");
    invalidWorkspace.Capture();
    var invalidOutput = Path.Combine(invalidWorkspace.RootPath, "invalid-definition-output.json");
    var invalid = Assert.Throws<EvidenceException>(() =>
        new MatrixInitializationService().Initialize(
            invalidWorkspace.BundlePath,
            invalidDefinitionPath,
            invalidOutput));
    Assert.Contains("exact 31 ordered scenarios", invalid.Message);
    Assert.False(File.Exists(invalidOutput), "An internally inconsistent definition must not create output.");
}

static void MatrixInitializationRejectsBundleAndPathViolations()
{
    using (var workspace = new TestWorkspace())
    {
        EvidenceManifest manifest = workspace.Capture();
        var definitionPath = Path.Combine(
            workspace.RepositoryPath,
            "evidence",
            "acceptance-matrix.definition.json");
        var artifact = manifest.Files.Single(file => file.Role == "CandidateArtifact");
        File.AppendAllText(EvidenceBundle.ResolveBundlePath(workspace.BundlePath, artifact.Path), "tampered");
        var outputPath = Path.Combine(workspace.RootPath, "tampered-bundle-output.json");
        Assert.Throws<EvidenceException>(() =>
            new MatrixInitializationService().Initialize(
                workspace.BundlePath,
                definitionPath,
                outputPath));
        Assert.False(File.Exists(outputPath), "An invalid bundle must not create matrix output.");
    }

    using (var workspace = new TestWorkspace())
    {
        workspace.Capture();
        var definitionPath = Path.Combine(
            workspace.RepositoryPath,
            "evidence",
            "acceptance-matrix.definition.json");
        var insideBundle = Path.Combine(workspace.BundlePath, "private-matrix.json");
        var inside = Assert.Throws<EvidenceException>(() =>
            new MatrixInitializationService().Initialize(
                workspace.BundlePath,
                definitionPath,
                insideBundle));
        Assert.Contains("outside the evidence bundle", inside.Message);
        Assert.False(File.Exists(insideBundle), "The evidence bundle must remain unchanged.");

        if (!OperatingSystem.IsWindows())
        {
            var privateDirectory = Path.Combine(workspace.RootPath, "private-directory");
            Directory.CreateDirectory(privateDirectory);
            var linkedDirectory = Path.Combine(workspace.RootPath, "linked-directory");
            try
            {
                Directory.CreateSymbolicLink(linkedDirectory, privateDirectory);
                var linkedOutput = Path.Combine(linkedDirectory, "matrix.json");
                var linked = Assert.Throws<EvidenceException>(() =>
                    new MatrixInitializationService().Initialize(
                        workspace.BundlePath,
                        definitionPath,
                        linkedOutput));
                Assert.Contains("symbolic links", linked.Message);
                Assert.False(File.Exists(linkedOutput), "A linked output path must not be written.");
            }
            catch (Exception exception) when (exception is IOException
                                              or UnauthorizedAccessException
                                              or PlatformNotSupportedException)
            {
            }
        }
    }
}

static void GateBlocksIncompleteMatrix()
{
    using var workspace = new TestWorkspace();
    workspace.Capture();
    var gate = new GateService().Evaluate(
        workspace.BundlePath,
        Path.Combine(workspace.RepositoryPath, "evidence", "acceptance-matrix.definition.json"),
        Path.Combine(workspace.RepositoryPath, "evidence", "acceptance-matrix.template.json"));
    Assert.False(gate.Eligible, "The current NotRun template must never pass the gate.");
    Assert.True(gate.Errors.Any(error => error.Contains("is not Pass", StringComparison.Ordinal)), "NotRun rows should be reported.");

    var command = CaptureConsole(() => ProgramEntry.Run(
    [
        "gate",
        "--bundle",
        workspace.BundlePath,
        "--definition",
        Path.Combine(workspace.RepositoryPath, "evidence", "acceptance-matrix.definition.json"),
        "--matrix",
        Path.Combine(workspace.RepositoryPath, "evidence", "acceptance-matrix.template.json"),
    ]));
    Assert.Equal(1, command.ExitCode);
    Assert.Equal(string.Empty, command.StandardOutput.Trim());
}

static void GateRejectsStructuralEvidenceAsRuntime()
{
    using var workspace = new TestWorkspace();
    var fixture = CreateCompleteGateFixture(workspace);
    fixture.Results.Results[0].EvidenceIds.Add("build-stdout");
    JsonFiles.Write(fixture.ResultsPath, fixture.Results);

    var gate = new GateService().Evaluate(
        workspace.BundlePath,
        fixture.DefinitionPath,
        fixture.ResultsPath);
    Assert.False(gate.Eligible, "Structural build records must not count as gameplay evidence.");
    Assert.True(
        gate.Errors.Any(error => error.Contains(
            "structural build evidence instead of runtime evidence",
            StringComparison.Ordinal)),
        "The structural-evidence violation should be reported explicitly.");
}

static void GateRejectsRuntimeIdentityMismatch()
{
    using var workspace = new TestWorkspace();
    var fixture = CreateCompleteGateFixture(
        workspace,
        identity => identity.LoadedArtifactSha256 = Hashing.Sha256Text("different artifact"));

    var gate = new GateService().Evaluate(
        workspace.BundlePath,
        fixture.DefinitionPath,
        fixture.ResultsPath);
    Assert.False(gate.Eligible, "A runtime identity for another binary must block eligibility.");
    Assert.True(
        gate.Errors.Any(error => error.Contains("RuntimeIdentity does not bind", StringComparison.Ordinal)),
        "The runtime-identity mismatch should be reported explicitly.");
}

static void GateAcceptsCompleteBoundMatrix()
{
    using var workspace = new TestWorkspace();
    var fixture = CreateCompleteGateFixture(workspace);
    var gate = new GateService().Evaluate(
        workspace.BundlePath,
        fixture.DefinitionPath,
        fixture.ResultsPath);
    Assert.True(gate.Eligible, string.Join(" ", gate.Errors));

    var command = CaptureConsole(() => ProgramEntry.Run(
    [
        "gate",
        "--bundle",
        workspace.BundlePath,
        "--definition",
        fixture.DefinitionPath,
        "--matrix",
        fixture.ResultsPath,
    ]));
    Assert.Equal(0, command.ExitCode);
    Assert.Equal("eligible_for_maintainer_review", command.StandardOutput.Trim());
    Assert.Equal(string.Empty, command.StandardError.Trim());
}

static GateFixture CreateCompleteGateFixture(
    TestWorkspace workspace,
    Action<RuntimeIdentityEvidence>? mutateRuntimeIdentity = null)
{
    var manifest = workspace.Capture();
    var definitionPath = Path.Combine(
        workspace.RepositoryPath,
        "evidence",
        "acceptance-matrix.definition.json");
    var definition = JsonFiles.Read<MatrixDefinition>(definitionPath);

    var artifact = manifest.Files.Single(file => file.Role == "CandidateArtifact");
    var runtimeIdentity = new RuntimeIdentityEvidence
    {
        SchemaVersion = 1,
        Commit = manifest.Source.BeforeBuild.Commit,
        ArtifactSetSha256 = manifest.ArtifactSetSha256,
        LoadedArtifactSha256 = artifact.Sha256,
        GameBuild = manifest.Project.TargetGameBuild,
        ToolchainVersion = manifest.Toolchain.OperatorAttestedVersion,
        LoadedModVersion = manifest.Project.ModVersion,
        CapturedUtc = DateTimeOffset.UtcNow,
    };
    mutateRuntimeIdentity?.Invoke(runtimeIdentity);
    var identitySource = Path.Combine(workspace.RootPath, "runtime-identity.json");
    JsonFiles.Write(identitySource, runtimeIdentity);
    manifest = new AttachService().Attach(
        workspace.BundlePath,
        "runtime-identity",
        "RuntimeIdentity",
        identitySource);

    var evidenceByScenario = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    foreach (var scenario in definition.Scenarios)
    {
        var evidenceIds = new List<string> { "runtime-identity" };
        var playerId = $"{scenario.Id}-player-log";
        manifest = AttachScenarioEvidence(
            workspace,
            playerId,
            "PlayerLog",
            $"{scenario.Id} observed: {scenario.ExpectedOutcome}");
        evidenceIds.Add(playerId);

        foreach (var role in scenario.RequiredEvidenceRoles
                     .Where(role => role is not "RuntimeIdentity" and not "PlayerLog"))
        {
            var evidenceId = $"{scenario.Id}-{EvidenceRoleSlug(role)}";
            manifest = AttachScenarioEvidence(
                workspace,
                evidenceId,
                role,
                $"{scenario.Id} sanitized {role} observation");
            evidenceIds.Add(evidenceId);
        }

        evidenceByScenario.Add(scenario.Id, evidenceIds);
    }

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
        Tester = "Release tester",
        TestedUtc = DateTimeOffset.UtcNow.ToString("O"),
        SaveCopyId = "disposable-city-copy-01",
        Results = definition.Scenarios.Select(scenario => new MatrixScenarioResult
        {
            Id = scenario.Id,
            Status = "Pass",
            Variants = [.. scenario.RequiredVariants],
            EvidenceIds = evidenceByScenario[scenario.Id],
            Notes = $"Observed the expected outcome for {scenario.Id} in every required variant.",
        }).ToList(),
    };
    var resultsPath = Path.Combine(workspace.RootPath, "completed-matrix.json");
    JsonFiles.Write(resultsPath, results);
    manifest = new AttachService().Attach(
        workspace.BundlePath,
        "acceptance-matrix-results",
        "MatrixResults",
        resultsPath);
    return new GateFixture(manifest, definitionPath, results, resultsPath);
}

static EvidenceManifest AttachScenarioEvidence(
    TestWorkspace workspace,
    string id,
    string role,
    string content)
{
    var source = Path.Combine(workspace.RootPath, $"{id}.txt");
    File.WriteAllText(source, content);
    return new AttachService().Attach(workspace.BundlePath, id, role, source);
}

static string EvidenceRoleSlug(string role)
{
    return role switch
    {
        "ModdingLog" => "modding-log",
        "FerryTerminalMetrics" => "ferry-metrics",
        "TrainTerminusMetrics" => "train-metrics",
        "PerformanceMetrics" => "performance-metrics",
        _ => throw new InvalidOperationException($"No test evidence slug is defined for role {role}."),
    };
}

static void HashMatchesKnownVector()
{
    Assert.Equal(
        "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
        Hashing.Sha256Text("abc"));
}

static void CliRejectsUnknownOption()
{
    var options = CliOptions.Parse(["--repo", ".", "--property", "RunArbitraryTarget=true"]);
    var exception = Assert.Throws<EvidenceException>(() => options.RequireOnly("repo"));
    Assert.Contains("Arbitrary build options are not accepted", exception.Message);
}

static ConsoleCapture CaptureConsole(Func<int> action)
{
    var previousOut = Console.Out;
    var previousError = Console.Error;
    using var output = new StringWriter();
    using var error = new StringWriter();
    try
    {
        Console.SetOut(output);
        Console.SetError(error);
        var exitCode = action();
        return new ConsoleCapture(exitCode, output.ToString(), error.ToString());
    }
    finally
    {
        Console.SetOut(previousOut);
        Console.SetError(previousError);
    }
}

sealed record ConsoleCapture(int ExitCode, string StandardOutput, string StandardError);

sealed record GateFixture(
    EvidenceManifest Manifest,
    string DefinitionPath,
    MatrixResults Results,
    string ResultsPath);

sealed class TestWorkspace : IDisposable
{
    public const string ValidProject = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net8.0</TargetFramework>
            <Version>0.1.0</Version>
            <CitiesSkylinesGameVersion>1.6.0f1</CitiesSkylinesGameVersion>
          </PropertyGroup>
          <Import Project="$([System.Environment]::GetEnvironmentVariable('CSII_TOOLPATH', 'EnvironmentVariableTarget.User'))\Mod.props" />
          <Import Project="$([System.Environment]::GetEnvironmentVariable('CSII_TOOLPATH', 'EnvironmentVariableTarget.User'))\Mod.targets" />
        </Project>
        """;

    private readonly ProcessCommandRunner _realRunner = new();

    public TestWorkspace(string? project = null)
    {
        RootPath = Path.Combine(Path.GetTempPath(), $"tso-release-evidence-{Guid.NewGuid():N}");
        RepositoryPath = Path.Combine(RootPath, "repository");
        ToolchainPath = Path.Combine(RootPath, "official-toolchain");
        ArtifactPath = Path.Combine(RootPath, "candidate.modbin");
        BundlePath = Path.Combine(RootPath, "bundle");
        Directory.CreateDirectory(Path.Combine(RepositoryPath, "src", "TaxiStandOrganizer"));
        Directory.CreateDirectory(Path.Combine(RepositoryPath, "evidence"));
        Directory.CreateDirectory(ToolchainPath);
        File.WriteAllText(
            Path.Combine(RepositoryPath, PreflightService.ProjectRelativePath.Replace('/', Path.DirectorySeparatorChar)),
            project ?? ValidProject);
        File.WriteAllText(Path.Combine(RepositoryPath, ".gitignore"), "*.hidden.cs\n");

        var sourceRoot = FindSourceRoot();
        File.Copy(
            Path.Combine(sourceRoot, "evidence", "acceptance-matrix.definition.json"),
            Path.Combine(RepositoryPath, "evidence", "acceptance-matrix.definition.json"));
        File.Copy(
            Path.Combine(sourceRoot, "evidence", "acceptance-matrix.template.json"),
            Path.Combine(RepositoryPath, "evidence", "acceptance-matrix.template.json"));
        File.WriteAllText(Path.Combine(ToolchainPath, "Mod.props"), "<Project />");
        File.WriteAllText(Path.Combine(ToolchainPath, "Mod.targets"), "<Project />");
        Git("init");
        Git("config", "user.email", "release-tests@example.invalid");
        Git("config", "user.name", "Release Evidence Tests");
        Git("add", ".");
        Git("commit", "-m", "test fixture");

        Host = new FakeHostEnvironment(ToolchainPath, Path.Combine(RootPath, "private-user"));
        Runner = new RoutingCommandRunner(
            _realRunner,
            RepositoryPath,
            ToolchainPath,
            BundlePath,
            ArtifactPath);
    }

    public string RootPath { get; }

    public string RepositoryPath { get; }

    public string ToolchainPath { get; }

    public string ArtifactPath { get; }

    public string BundlePath { get; }

    public FakeHostEnvironment Host { get; }

    public RoutingCommandRunner Runner { get; }

    public PreflightService CreatePreflight() => new(Runner, Host);

    public EvidenceManifest Capture()
    {
        return new CaptureService(Runner, Host).Capture(new CaptureOptions
        {
            RepositoryPath = RepositoryPath,
            OutputPath = BundlePath,
            GameBuild = "1.6.0f1",
            ToolchainVersion = "official-test-toolchain",
            ArtifactPaths = [ArtifactPath],
        });
    }

    public string Git(params string[] arguments)
    {
        var result = _realRunner.Run(new CommandSpec("git", arguments, RepositoryPath, TimeSpan.FromMinutes(1)));
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Git fixture command failed: {result.StandardError}");
        }

        return result.StandardOutput;
    }

    public static string FindSourceRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "evidence", "acceptance-matrix.definition.json")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate the repository evidence directory.");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(RootPath, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

sealed class FakeHostEnvironment : IHostEnvironment
{
    private readonly string? _toolchainPath;

    public FakeHostEnvironment(string? toolchainPath, string? userProfile)
    {
        _toolchainPath = toolchainPath;
        UserProfileDirectory = userProfile;
    }

    public bool IsWindows => true;

    public string? UserProfileDirectory { get; }

    public string? GetUserEnvironmentVariable(string name)
    {
        return name == "CSII_TOOLPATH" ? _toolchainPath : null;
    }
}

sealed class RoutingCommandRunner : ICommandRunner
{
    private readonly ICommandRunner _realRunner;
    private readonly string _repositoryPath;
    private readonly string _toolchainPath;
    private readonly string _bundlePath;
    private readonly DateTimeOffset _commandEpoch = DateTimeOffset.UtcNow.AddMinutes(-1);
    private int _dotnetCount;

    public RoutingCommandRunner(
        ICommandRunner realRunner,
        string repositoryPath,
        string toolchainPath,
        string bundlePath,
        string artifactPath)
    {
        _realRunner = realRunner;
        _repositoryPath = repositoryPath;
        _toolchainPath = toolchainPath;
        _bundlePath = bundlePath;
        ArtifactPath = artifactPath;
    }

    public List<CommandSpec> DotnetCalls { get; } = [];

    public Action<int, CommandSpec>? OnDotnet { get; set; }

    public string ArtifactPath { get; set; }

    public CommandResult Run(CommandSpec command)
    {
        if (command.FileName != "dotnet")
        {
            return _realRunner.Run(command);
        }

        DotnetCalls.Add(command);
        _dotnetCount++;
        OnDotnet?.Invoke(_dotnetCount, command);
        if (_dotnetCount == 2
            && !File.Exists(ArtifactPath)
            && !Directory.Exists(ArtifactPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ArtifactPath)!);
            File.WriteAllBytes(ArtifactPath, [0, 1, 2, 3, 4, 255]);
        }
        var startedUtc = _commandEpoch.AddSeconds((_dotnetCount - 1) * 2);
        return new CommandResult(
            0,
            $"Built {_repositoryPath} with {_toolchainPath}; evidence {_bundlePath}",
            string.Empty,
            startedUtc,
            startedUtc.AddSeconds(1));
    }
}

static class Assert
{
    public static void True(bool condition, string message = "Expected true.")
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    public static void False(bool condition, string message = "Expected false.") => True(!condition, message);

    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
        }
    }

    public static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual)
    {
        if (!expected.SequenceEqual(actual))
        {
            throw new InvalidOperationException("Sequences differ.");
        }
    }

    public static void Contains(string expectedSubstring, string actual)
    {
        if (!actual.Contains(expectedSubstring, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected text to contain '{expectedSubstring}'.");
        }
    }

    public static void DoesNotContain(string unexpectedSubstring, string actual)
    {
        if (actual.Contains(unexpectedSubstring, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Text unexpectedly contained '{unexpectedSubstring}'.");
        }
    }

    public static TException Throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException exception)
        {
            return exception;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
