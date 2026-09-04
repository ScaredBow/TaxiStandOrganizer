namespace TaxiStandOrganizer.ReleaseEvidence;

public sealed class VerifyService
{
    public EvidenceManifest Verify(string bundlePath)
    {
        var root = Path.GetFullPath(bundlePath);
        if (!Directory.Exists(root))
        {
            throw new EvidenceException("The evidence bundle does not exist.");
        }

        PathSafety.RejectReparsePointsTo(root);
        var manifestPath = Path.Combine(root, EvidenceBundle.ManifestFileName);
        var manifestHashPath = Path.Combine(root, EvidenceBundle.ManifestHashFileName);
        var sumsPath = Path.Combine(root, EvidenceBundle.SumsFileName);
        if (!File.Exists(manifestPath) || !File.Exists(manifestHashPath) || !File.Exists(sumsPath))
        {
            throw new EvidenceException("The evidence bundle is missing its manifest integrity files.");
        }

        PathSafety.RejectReparsePointsBetween(root, manifestPath);
        PathSafety.RejectReparsePointsBetween(root, manifestHashPath);
        PathSafety.RejectReparsePointsBetween(root, sumsPath);

        var expectedManifestHash = ReadDetachedManifestHash(manifestHashPath);
        var actualManifestHash = Hashing.Sha256File(manifestPath);
        if (!string.Equals(expectedManifestHash, actualManifestHash, StringComparison.Ordinal))
        {
            throw new EvidenceException("The evidence manifest hash does not match.");
        }

        var manifest = EvidenceBundle.ReadManifest(root);
        if (manifest.SchemaVersion != 1
            || manifest.State != "built_unverified"
            || manifest.PrivacyClassification != "private_sanitized_evidence")
        {
            throw new EvidenceException("The evidence manifest schema or state is not accepted.");
        }

        if (manifest.Files is null
            || manifest.Commands is null
            || manifest.Files.Count is 0 or > 4096)
        {
            throw new EvidenceException("The evidence manifest is missing required collections.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            if (file is null
                || !IsSafeIdentifier(file.Id)
                || !IsSafeIdentifier(file.Role)
                || !IsAcceptedManifestRole(file.Role)
                || string.IsNullOrWhiteSpace(file.Path)
                || file.Length < 0
                || !IsSha256(file.Sha256))
            {
                throw new EvidenceException("The evidence manifest contains an invalid file record.");
            }

            var normalized = PathSafety.NormalizeRelative(file.Path);
            if (!string.Equals(normalized, file.Path, StringComparison.Ordinal)
                || !ids.Add(file.Id)
                || !paths.Add(normalized))
            {
                throw new EvidenceException("The evidence manifest contains duplicate IDs or paths.");
            }

            var fullPath = EvidenceBundle.ResolveBundlePath(root, normalized);
            if (!File.Exists(fullPath))
            {
                throw new EvidenceException("A manifest evidence file is missing.");
            }

            PathSafety.RejectReparsePoint(fullPath);
            var information = new FileInfo(fullPath);
            if (information.Length != file.Length
                || !string.Equals(Hashing.Sha256File(fullPath), file.Sha256, StringComparison.Ordinal))
            {
                throw new EvidenceException("An evidence file length or SHA-256 digest does not match the manifest.");
            }

            if (file.Role is not "CandidateArtifact" and not "SourceStatus")
            {
                AttachmentPrivacy.Validate(file.Role, fullPath);
            }
        }

        var expectedArtifactSet = EvidenceBundle.CalculateArtifactSetSha256(manifest.Files);
        if (!string.Equals(expectedArtifactSet, manifest.ArtifactSetSha256, StringComparison.Ordinal))
        {
            throw new EvidenceException("The candidate artifact-set digest does not match the manifest entries.");
        }

        ValidateManifestSemantics(manifest);

        var expectedSums = string.Join(
            "\n",
            manifest.Files.OrderBy(file => file.Path, StringComparer.Ordinal)
                .Select(file => $"{file.Sha256}  {file.Path}"));
        if (expectedSums.Length != 0)
        {
            expectedSums += "\n";
        }

        var actualSums = AtomicFiles.ReadUtf8Bounded(sumsPath, 8L * 1024L * 1024L)
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        if (!string.Equals(expectedSums, actualSums, StringComparison.Ordinal))
        {
            throw new EvidenceException("SHA256SUMS does not exactly match the evidence manifest.");
        }

        RequireNoUnexpectedFiles(root, manifest.Files);
        return manifest;
    }

    private static void ValidateManifestSemantics(EvidenceManifest manifest)
    {
        if (!PathSafety.IsSafeLabel(manifest.CandidateId)
            || manifest.CreatedUtc == default
            || manifest.CreatedUtc.Offset != TimeSpan.Zero
            || manifest.CreatedUtc > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            throw new EvidenceException("The candidate identity or creation time is invalid.");
        }

        SourceState? before = manifest.Source?.BeforeBuild;
        SourceState? after = manifest.Source?.AfterBuild;
        var emptyStatusHash = Hashing.Sha256Text(string.Empty);
        if (before is null
            || after is null
            || !before.Clean
            || !after.Clean
            || !string.Equals(before.Commit, after.Commit, StringComparison.Ordinal)
            || !string.Equals(before.Tree, after.Tree, StringComparison.Ordinal)
            || !string.Equals(before.ObjectFormat, after.ObjectFormat, StringComparison.Ordinal)
            || !IsGitObjectId(before.Commit, before.ObjectFormat)
            || !IsGitObjectId(before.Tree, before.ObjectFormat)
            || !string.Equals(before.DirtyStatusSha256, emptyStatusHash, StringComparison.Ordinal)
            || !string.Equals(after.DirtyStatusSha256, emptyStatusHash, StringComparison.Ordinal)
            || !string.IsNullOrEmpty(before.Ref)
            || !string.IsNullOrEmpty(after.Ref)
            || !string.IsNullOrEmpty(before.Upstream)
            || !string.IsNullOrEmpty(after.Upstream)
            || !string.IsNullOrEmpty(before.RemoteFingerprint)
            || !string.IsNullOrEmpty(after.RemoteFingerprint)
            || !string.Equals(before.StatusPorcelainV2Base64, string.Empty, StringComparison.Ordinal)
            || !string.Equals(after.StatusPorcelainV2Base64, string.Empty, StringComparison.Ordinal))
        {
            throw new EvidenceException("The manifest does not prove one exact clean source commit and tree before and after build.");
        }

        if (!manifest.CandidateId.StartsWith(
                $"{before.Commit[..12]}-",
                StringComparison.Ordinal))
        {
            throw new EvidenceException("The candidate identity is not bound to the captured commit.");
        }

        ToolchainEvidence? toolchain = manifest.Toolchain;
        if (toolchain is null
            || !PathSafety.IsSafeLabel(toolchain.OperatorAttestedVersion)
            || !IsSha256(toolchain.ToolPathFingerprint)
            || !IsToolchainFile(toolchain.ModProps, "Mod.props")
            || !IsToolchainFile(toolchain.ModTargets, "Mod.targets"))
        {
            throw new EvidenceException("The manifest toolchain evidence is incomplete or invalid.");
        }

        ProjectEvidence? project = manifest.Project;
        if (project is null
            || !string.Equals(
                project.ProjectPath,
                PreflightService.ProjectRelativePath,
                StringComparison.Ordinal)
            || !IsSha256(project.ProjectSha256)
            || !PathSafety.IsSafeLabel(project.TargetGameBuild)
            || !PathSafety.IsSafeLabel(project.ModVersion)
            || !project.ExactUnconditionalImportsValidated
            || !IsSha256(manifest.MatrixDefinitionSha256))
        {
            throw new EvidenceException("The manifest project or matrix-definition evidence is incomplete or invalid.");
        }

        if (manifest.Commands.Count != 2
            || !IsExactSuccessfulCommand(
                manifest.Commands[0],
                "clean",
                [
                    "clean",
                    PreflightService.ProjectRelativePath,
                    "--configuration",
                    "Release",
                    "--nologo",
                    "--verbosity",
                    "normal",
                ])
            || !IsExactSuccessfulCommand(
                manifest.Commands[1],
                "build",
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
                ]))
        {
            throw new EvidenceException("The manifest does not contain the two exact successful fixed build commands.");
        }

        BuildCommandEvidence cleanCommand = manifest.Commands[0];
        BuildCommandEvidence buildCommand = manifest.Commands[1];
        if (cleanCommand.StartedUtc.Offset != TimeSpan.Zero
            || cleanCommand.EndedUtc.Offset != TimeSpan.Zero
            || buildCommand.StartedUtc.Offset != TimeSpan.Zero
            || buildCommand.EndedUtc.Offset != TimeSpan.Zero
            || cleanCommand.EndedUtc > buildCommand.StartedUtc
            || buildCommand.EndedUtc > manifest.CreatedUtc
            || manifest.CreatedUtc - cleanCommand.StartedUtc > TimeSpan.FromHours(2)
            || cleanCommand.EndedUtc - cleanCommand.StartedUtc > TimeSpan.FromMinutes(30)
            || buildCommand.EndedUtc - buildCommand.StartedUtc > TimeSpan.FromMinutes(30))
        {
            throw new EvidenceException("The fixed build-command timeline is invalid or non-sequential.");
        }

        List<EvidenceFileRecord> artifacts = manifest.Files
            .Where(file => file.Role == "CandidateArtifact")
            .OrderBy(file => file.Id, StringComparer.Ordinal)
            .ToList();
        if (artifacts.Count == 0
            || artifacts.Count > 999
            || artifacts.Any(file => file.Length <= 0
                || !file.Path.StartsWith("artifacts/", StringComparison.Ordinal))
            || !artifacts.Select(file => file.Id).SequenceEqual(
                Enumerable.Range(1, artifacts.Count).Select(number => $"artifact-{number:D3}"),
                StringComparer.Ordinal)
            || !IsSha256(manifest.ArtifactSetSha256))
        {
            throw new EvidenceException("The manifest contains no valid candidate artifact set.");
        }

        var filesById = manifest.Files
            .Where(file => file is not null)
            .ToDictionary(file => file.Id, StringComparer.Ordinal);
        foreach (BuildCommandEvidence command in manifest.Commands)
        {
            if (!HasRole(filesById, command.StandardOutputEvidenceId, "BuildStdout")
                || !HasRole(filesById, command.StandardErrorEvidenceId, "BuildStderr"))
            {
                throw new EvidenceException("A fixed build command is not bound to its captured stdout and stderr files.");
            }
        }

        if (manifest.Files.Count(file => file.Role == "SourceStatus") != 2
            || manifest.Files.Count(file => file.Role == "BuildStdout") != 2
            || manifest.Files.Count(file => file.Role == "BuildStderr") != 2
            || !HasRoleAndPath(
                filesById,
                "source-status-before",
                "SourceStatus",
                "source/status-before.porcelain-v2")
            || !HasRoleAndPath(
                filesById,
                "source-status-after",
                "SourceStatus",
                "source/status-after.porcelain-v2")
            || !HasRoleAndPath(filesById, "clean-stdout", "BuildStdout", "logs/clean.stdout.log")
            || !HasRoleAndPath(filesById, "clean-stderr", "BuildStderr", "logs/clean.stderr.log")
            || !HasRoleAndPath(filesById, "build-stdout", "BuildStdout", "logs/build.stdout.log")
            || !HasRoleAndPath(filesById, "build-stderr", "BuildStderr", "logs/build.stderr.log"))
        {
            throw new EvidenceException("The manifest structural evidence records are incomplete or ambiguous.");
        }

        foreach (string statusId in new[] { "source-status-before", "source-status-after" })
        {
            EvidenceFileRecord status = filesById[statusId];
            if (status.Length != 0 || !string.Equals(status.Sha256, emptyStatusHash, StringComparison.Ordinal))
            {
                throw new EvidenceException("A clean candidate must have empty before/after source-status evidence.");
            }
        }

        if (manifest.Files.Any(file => AttachmentPrivacy.IsAttachableEvidenceRole(file.Role)
            && !file.Path.StartsWith("attachments/", StringComparison.Ordinal)))
        {
            throw new EvidenceException("Runtime evidence must reside under the bundle attachments directory.");
        }
    }

    private static bool IsExactSuccessfulCommand(
        BuildCommandEvidence? command,
        string expectedName,
        IReadOnlyList<string> expectedArguments)
    {
        return command is not null
            && string.Equals(command.Name, expectedName, StringComparison.Ordinal)
            && string.Equals(command.Executable, "dotnet", StringComparison.Ordinal)
            && string.Equals(command.WorkingDirectory, ".", StringComparison.Ordinal)
            && command.ExitCode == 0
            && command.StartedUtc != default
            && command.EndedUtc >= command.StartedUtc
            && command.Arguments is not null
            && command.Arguments.SequenceEqual(expectedArguments, StringComparer.Ordinal)
            && string.Equals(
                command.StandardOutputEvidenceId,
                $"{expectedName}-stdout",
                StringComparison.Ordinal)
            && string.Equals(
                command.StandardErrorEvidenceId,
                $"{expectedName}-stderr",
                StringComparison.Ordinal);
    }

    private static bool IsToolchainFile(ToolchainFileEvidence? file, string expectedName)
    {
        return file is not null
            && string.Equals(file.Name, expectedName, StringComparison.Ordinal)
            && file.Length > 0
            && IsSha256(file.Sha256);
    }

    private static bool HasRole(
        IReadOnlyDictionary<string, EvidenceFileRecord> files,
        string id,
        string role)
    {
        return files.TryGetValue(id, out EvidenceFileRecord? file)
            && string.Equals(file.Role, role, StringComparison.Ordinal);
    }

    private static bool HasRoleAndPath(
        IReadOnlyDictionary<string, EvidenceFileRecord> files,
        string id,
        string role,
        string path)
    {
        return files.TryGetValue(id, out EvidenceFileRecord? file)
            && string.Equals(file.Role, role, StringComparison.Ordinal)
            && string.Equals(file.Path, path, StringComparison.Ordinal);
    }

    private static bool IsAcceptedManifestRole(string role)
    {
        return role is "CandidateArtifact" or "SourceStatus" or "BuildStdout" or "BuildStderr"
            || AttachmentPrivacy.IsAttachableEvidenceRole(role);
    }

    private static bool IsGitObjectId(string? value, string? objectFormat)
    {
        int expectedLength = objectFormat switch
        {
            "sha1" => 40,
            "sha256" => 64,
            _ => 0,
        };
        return value is not null
            && value.Length == expectedLength
            && value.All(Uri.IsHexDigit);
    }

    private static bool IsSha256(string? value)
    {
        return value is not null && value.Length == 64 && value.All(Uri.IsHexDigit);
    }

    private static bool IsSafeIdentifier(string? value)
    {
        return value is not null
            && value.Length is > 0 and <= 64
            && char.IsLetterOrDigit(value[0])
            && value.All(character => char.IsLetterOrDigit(character)
                || character is '.' or '_' or '-');
    }

    private static string ReadDetachedManifestHash(string path)
    {
        var content = AtomicFiles.ReadUtf8Bounded(path, 256)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .TrimEnd('\n');
        var suffix = $"  {EvidenceBundle.ManifestFileName}";
        if (!content.EndsWith(suffix, StringComparison.Ordinal))
        {
            throw new EvidenceException("The detached manifest hash file has an invalid format.");
        }

        var hash = content[..^suffix.Length];
        if (hash.Length != 64 || hash.Any(character => !Uri.IsHexDigit(character)))
        {
            throw new EvidenceException("The detached manifest hash is not SHA-256.");
        }

        return hash.ToLowerInvariant();
    }

    private static void RequireNoUnexpectedFiles(string root, IEnumerable<EvidenceFileRecord> files)
    {
        var expected = new HashSet<string>(
            files.Select(file => PathSafety.NormalizeRelative(file.Path)),
            StringComparer.OrdinalIgnoreCase)
        {
            EvidenceBundle.ManifestFileName,
            EvidenceBundle.ManifestHashFileName,
            EvidenceBundle.SumsFileName,
        };
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count != 0)
        {
            var directory = pending.Pop();
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                PathSafety.RejectReparsePoint(path);
                if (Directory.Exists(path))
                {
                    pending.Push(path);
                    continue;
                }

                var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (!expected.Remove(relative))
                {
                    throw new EvidenceException("The evidence bundle contains an unmanifested file.");
                }
            }
        }

        if (expected.Count != 0)
        {
            throw new EvidenceException("The evidence bundle is missing a required integrity or evidence file.");
        }
    }
}
