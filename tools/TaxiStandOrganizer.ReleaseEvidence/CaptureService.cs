using System.Text;

namespace TaxiStandOrganizer.ReleaseEvidence;

public sealed class CaptureService
{
    private static readonly TimeSpan BuildTimeout = TimeSpan.FromMinutes(30);
    private static readonly IReadOnlyList<string> CleanArguments =
    [
        "clean",
        PreflightService.ProjectRelativePath,
        "--configuration",
        "Release",
        "--nologo",
        "--verbosity",
        "normal",
    ];

    private static readonly IReadOnlyList<string> BuildArguments =
    [
        "build",
        PreflightService.ProjectRelativePath,
        "--configuration",
        "Release",
        "--no-incremental",
        "--warnaserror",
        "--nologo",
        "--verbosity",
        "normal",
    ];

    private readonly ICommandRunner _runner;
    private readonly IHostEnvironment _host;
    private readonly PreflightService _preflight;

    public CaptureService(ICommandRunner runner, IHostEnvironment host)
    {
        _runner = runner;
        _host = host;
        _preflight = new PreflightService(runner, host);
    }

    public EvidenceManifest Capture(CaptureOptions options)
    {
        if (!PathSafety.IsSafeLabel(options.GameBuild)
            || !PathSafety.IsSafeLabel(options.ToolchainVersion))
        {
            throw new EvidenceException(
                "The exact game build and operator-attested toolchain version must be non-private version labels.");
        }

        if (options.ArtifactPaths is null
            || options.ArtifactPaths.Count is 0 or > 64
            || options.ArtifactPaths.Any(string.IsNullOrWhiteSpace))
        {
            throw new EvidenceException("Between one and 64 explicit post-processed artifact paths are required.");
        }

        var before = _preflight.Run(options.RepositoryPath, options.ToolchainVersion);
        RequireSuccessfulPreflight(before);
        if (!string.Equals(
                options.GameBuild,
                before.ProjectTargetGameBuild,
                StringComparison.Ordinal))
        {
            throw new EvidenceException(
                "The requested game build does not exactly match CitiesSkylinesGameVersion in the reviewed project.");
        }
        var repositoryRoot = before.Source.RepositoryRoot;
        var output = Path.GetFullPath(options.OutputPath);
        PathSafety.RejectReparsePointsTo(output);
        if (PathSafety.IsWithin(output, repositoryRoot))
        {
            throw new EvidenceException("The runtime evidence bundle must be created outside the source repository.");
        }

        if (File.Exists(output) || Directory.Exists(output))
        {
            throw new EvidenceException("The evidence output path already exists; candidate bundles are never overwritten.");
        }

        ArtifactSnapshotter.RequireInputsAbsent(options.ArtifactPaths);

        Directory.CreateDirectory(output);
        Directory.CreateDirectory(Path.Combine(output, "logs"));
        Directory.CreateDirectory(Path.Combine(output, "source"));

        File.WriteAllBytes(Path.Combine(output, "source", "status-before.porcelain-v2"), before.Source.StatusPorcelainV2Bytes);
        var clean = RunBuildCommand(
            "clean",
            CleanArguments,
            repositoryRoot,
            options.RepositoryPath,
            output,
            before.Toolchain!.FullPath);
        WriteCommandLogs(output, clean);
        if (clean.Result.ExitCode != 0)
        {
            throw new EvidenceException("The fixed Release clean command failed; no candidate was admitted.");
        }


        // A clean target is not allowed to manufacture the candidate that the
        // subsequent build is meant to prove. Re-establish absence at the
        // exact handoff between the two fixed commands.
        ArtifactSnapshotter.RequireInputsAbsent(options.ArtifactPaths);

        var build = RunBuildCommand(
            "build",
            BuildArguments,
            repositoryRoot,
            options.RepositoryPath,
            output,
            before.Toolchain.FullPath);
        WriteCommandLogs(output, build);
        if (build.Result.ExitCode != 0)
        {
            throw new EvidenceException("The fixed Release build command failed; no candidate was admitted.");
        }

        var after = _preflight.Run(options.RepositoryPath, options.ToolchainVersion);
        RequireSuccessfulPreflight(after);
        RequireStableInputs(before, after);
        File.WriteAllBytes(Path.Combine(output, "source", "status-after.porcelain-v2"), after.Source.StatusPorcelainV2Bytes);

        var files = new List<EvidenceFileRecord>
        {
            EvidenceBundle.RecordFile(output, "source-status-before", "SourceStatus", "source/status-before.porcelain-v2"),
            EvidenceBundle.RecordFile(output, "source-status-after", "SourceStatus", "source/status-after.porcelain-v2"),
            EvidenceBundle.RecordFile(output, "clean-stdout", "BuildStdout", "logs/clean.stdout.log"),
            EvidenceBundle.RecordFile(output, "clean-stderr", "BuildStderr", "logs/clean.stderr.log"),
            EvidenceBundle.RecordFile(output, "build-stdout", "BuildStdout", "logs/build.stdout.log"),
            EvidenceBundle.RecordFile(output, "build-stderr", "BuildStderr", "logs/build.stderr.log"),
        };
        files.AddRange(ArtifactSnapshotter.Snapshot(output, options.ArtifactPaths));

        var projectPath = Path.Combine(
            repositoryRoot,
            PreflightService.ProjectRelativePath.Replace('/', Path.DirectorySeparatorChar));
        var definitionPath = Path.Combine(
            repositoryRoot,
            PreflightService.MatrixDefinitionRelativePath.Replace('/', Path.DirectorySeparatorChar));
        var manifest = new EvidenceManifest
        {
            CandidateId = $"{before.Source.Commit[..Math.Min(12, before.Source.Commit.Length)]}-{DateTimeOffset.UtcNow:yyyyMMddTHHmmssZ}",
            CreatedUtc = DateTimeOffset.UtcNow,
            Source = new SourceEvidence
            {
                BeforeBuild = SanitizeSourceState(before.Source),
                AfterBuild = SanitizeSourceState(after.Source),
            },
            Toolchain = SanitizeToolchain(before.Toolchain),
            Project = new ProjectEvidence
            {
                ProjectPath = PreflightService.ProjectRelativePath,
                ProjectSha256 = Hashing.Sha256File(projectPath),
                TargetGameBuild = before.ProjectTargetGameBuild,
                ModVersion = before.ProjectModVersion,
                ExactUnconditionalImportsValidated = true,
            },
            Commands = [ToEvidence(clean), ToEvidence(build)],
            Files = files,
            MatrixDefinitionSha256 = Hashing.Sha256File(definitionPath),
        };
        EvidenceBundle.Write(output, manifest);
        return manifest;
    }

    private BuildRun RunBuildCommand(
        string name,
        IReadOnlyList<string> arguments,
        string repositoryRoot,
        string repositoryAlias,
        string output,
        string toolPath)
    {
        var result = _runner.Run(new CommandSpec("dotnet", arguments, repositoryRoot, BuildTimeout));
        var redacted = new CommandResult(
            result.ExitCode,
            PrivacyRedactor.Redact(
                result.StandardOutput,
                (repositoryRoot, "<REPOSITORY>"),
                (repositoryAlias, "<REPOSITORY>"),
                (toolPath, "<CSII_TOOLPATH>"),
                (output, "<EVIDENCE>"),
                (_host.UserProfileDirectory, "<USERPROFILE>")),
            PrivacyRedactor.Redact(
                result.StandardError,
                (repositoryRoot, "<REPOSITORY>"),
                (repositoryAlias, "<REPOSITORY>"),
                (toolPath, "<CSII_TOOLPATH>"),
                (output, "<EVIDENCE>"),
                (_host.UserProfileDirectory, "<USERPROFILE>")),
            result.StartedUtc,
            result.EndedUtc);
        return new BuildRun(name, arguments.ToList(), redacted);
    }

    private static void WriteCommandLogs(string output, BuildRun build)
    {
        var stdoutPath = Path.Combine(output, "logs", $"{build.Name}.stdout.log");
        var stderrPath = Path.Combine(output, "logs", $"{build.Name}.stderr.log");
        File.WriteAllText(
            stdoutPath,
            build.Result.StandardOutput,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(
            stderrPath,
            build.Result.StandardError,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        AttachmentPrivacy.Validate("BuildStdout", stdoutPath);
        AttachmentPrivacy.Validate("BuildStderr", stderrPath);
    }

    private static BuildCommandEvidence ToEvidence(BuildRun build)
    {
        return new BuildCommandEvidence
        {
            Name = build.Name,
            Executable = "dotnet",
            Arguments = build.Arguments,
            WorkingDirectory = ".",
            StartedUtc = build.Result.StartedUtc,
            EndedUtc = build.Result.EndedUtc,
            ExitCode = build.Result.ExitCode,
            StandardOutputEvidenceId = $"{build.Name}-stdout",
            StandardErrorEvidenceId = $"{build.Name}-stderr",
        };
    }

    private static SourceState SanitizeSourceState(SourceState source)
    {
        return new SourceState
        {
            Commit = source.Commit,
            Tree = source.Tree,
            ObjectFormat = source.ObjectFormat,
            Ref = string.Empty,
            Upstream = string.Empty,
            RemoteFingerprint = string.Empty,
            Clean = source.Clean,
            DirtyStatusSha256 = source.DirtyStatusSha256,
            StatusPorcelainV2Base64 = source.StatusPorcelainV2Base64,
        };
    }

    private static ToolchainEvidence SanitizeToolchain(ToolchainEvidence toolchain)
    {
        return new ToolchainEvidence
        {
            ToolPathFingerprint = toolchain.ToolPathFingerprint,
            OperatorAttestedVersion = toolchain.OperatorAttestedVersion,
            ModProps = new ToolchainFileEvidence
            {
                Name = toolchain.ModProps.Name,
                Length = toolchain.ModProps.Length,
                Sha256 = toolchain.ModProps.Sha256,
            },
            ModTargets = new ToolchainFileEvidence
            {
                Name = toolchain.ModTargets.Name,
                Length = toolchain.ModTargets.Length,
                Sha256 = toolchain.ModTargets.Sha256,
            },
        };
    }

    private static void RequireSuccessfulPreflight(PreflightResult result)
    {
        if (!result.Success || result.Toolchain is null)
        {
            throw new EvidenceException(string.Join(" ", result.Errors));
        }
    }

    private static void RequireStableInputs(PreflightResult before, PreflightResult after)
    {
        if (!string.Equals(before.Source.Commit, after.Source.Commit, StringComparison.Ordinal)
            || !string.Equals(before.Source.Tree, after.Source.Tree, StringComparison.Ordinal)
            || !before.Source.Clean
            || !after.Source.Clean)
        {
            throw new EvidenceException("The exact source commit, tree, or clean state changed during the candidate build.");
        }

        var beforeToolchain = before.Toolchain!;
        var afterToolchain = after.Toolchain!;
        if (!string.Equals(beforeToolchain.ToolPathFingerprint, afterToolchain.ToolPathFingerprint, StringComparison.Ordinal)
            || !string.Equals(beforeToolchain.ModProps.Sha256, afterToolchain.ModProps.Sha256, StringComparison.Ordinal)
            || !string.Equals(beforeToolchain.ModTargets.Sha256, afterToolchain.ModTargets.Sha256, StringComparison.Ordinal)
            || beforeToolchain.ModProps.Length != afterToolchain.ModProps.Length
            || beforeToolchain.ModTargets.Length != afterToolchain.ModTargets.Length)
        {
            throw new EvidenceException("The user-level official-toolchain inputs changed during the candidate build.");
        }
    }

    private sealed record BuildRun(string Name, List<string> Arguments, CommandResult Result);
}
