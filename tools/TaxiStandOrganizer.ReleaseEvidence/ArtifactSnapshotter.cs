namespace TaxiStandOrganizer.ReleaseEvidence;

public static class ArtifactSnapshotter
{
    private static readonly HashSet<string> ProhibitedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".7z",
        ".bat",
        ".cmd",
        ".cok",
        ".com",
        ".crp",
        ".dmp",
        ".dylib",
        ".exe",
        ".log",
        ".msi",
        ".nupkg",
        ".pkg",
        ".pdb",
        ".ps1",
        ".rar",
        ".sav",
        ".save",
        ".sh",
        ".snupkg",
        ".so",
        ".tar",
        ".tgz",
        ".zip",
    };

    public static void RequireInputsAbsent(IReadOnlyList<string> explicitArtifactPaths)
    {
        var paths = explicitArtifactPaths.Select(Path.GetFullPath).ToList();
        for (var index = 0; index < paths.Count; index++)
        {
            var path = paths[index];
            PathSafety.RejectReparsePointsTo(path);
            if (File.Exists(path) || Directory.Exists(path))
            {
                throw new EvidenceException(
                    "Every explicit artifact path must be absent before the fixed build so provenance starts with this invocation.");
            }

            for (var otherIndex = 0; otherIndex < index; otherIndex++)
            {
                var other = paths[otherIndex];
                if (PathSafety.IsWithin(path, other) || PathSafety.IsWithin(other, path))
                {
                    throw new EvidenceException(
                        "Explicit artifact paths must be distinct and must not contain one another.");
                }
            }
        }
    }

    public static List<EvidenceFileRecord> Snapshot(
        string bundlePath,
        IReadOnlyList<string> explicitArtifactPaths)
    {
        if (explicitArtifactPaths.Count == 0)
        {
            throw new EvidenceException("At least one explicit post-processed artifact path is required.");
        }

        var records = new List<EvidenceFileRecord>();
        var artifactsRoot = Path.Combine(bundlePath, "artifacts");
        Directory.CreateDirectory(artifactsRoot);
        var fileNumber = 0;

        for (var inputNumber = 0; inputNumber < explicitArtifactPaths.Count; inputNumber++)
        {
            var input = Path.GetFullPath(explicitArtifactPaths[inputNumber]);
            PathSafety.RejectReparsePointsTo(input);
            if (PathSafety.IsWithin(input, bundlePath) || PathSafety.IsWithin(bundlePath, input))
            {
                throw new EvidenceException("Artifact inputs and the evidence bundle must not contain one another.");
            }

            if (File.Exists(input))
            {
                PathSafety.RejectReparsePoint(input);
                RejectProhibitedArtifact(input);
                fileNumber++;
                RequireArtifactCount(fileNumber);
                var destinationRelative = $"artifacts/{inputNumber + 1:D3}-{PathSafety.SafeName(Path.GetFileName(input))}";
                CopyStable(input, EvidenceBundle.ResolveBundlePath(bundlePath, destinationRelative));
                records.Add(EvidenceBundle.RecordFile(
                    bundlePath,
                    $"artifact-{fileNumber:D3}",
                    "CandidateArtifact",
                    destinationRelative));
                continue;
            }

            if (!Directory.Exists(input))
            {
                throw new EvidenceException("An explicit artifact input does not exist after the build.");
            }

            PathSafety.RejectReparsePoint(input);
            var directoryName = $"{inputNumber + 1:D3}-{PathSafety.SafeName(new DirectoryInfo(input).Name)}";
            foreach (var file in EnumerateFilesSafely(input))
            {
                RejectProhibitedArtifact(file);
                var child = Path.GetRelativePath(input, file).Replace('\\', '/');
                var destinationRelative = $"artifacts/{directoryName}/{child}";
                var destination = EvidenceBundle.ResolveBundlePath(bundlePath, destinationRelative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                CopyStable(file, destination);
                fileNumber++;
                RequireArtifactCount(fileNumber);
                records.Add(EvidenceBundle.RecordFile(
                    bundlePath,
                    $"artifact-{fileNumber:D3}",
                    "CandidateArtifact",
                    destinationRelative));
            }
        }

        if (records.Count == 0)
        {
            throw new EvidenceException("The explicit artifact inputs contained no regular files.");
        }

        return records;
    }

    private static void RequireArtifactCount(int count)
    {
        if (count > 999)
        {
            throw new EvidenceException("A candidate may contain at most 999 explicitly recorded artifact files.");
        }
    }

    private static void RejectProhibitedArtifact(string path)
    {
        var name = Path.GetFileName(path);
        var extension = Path.GetExtension(name);
        bool gameAssembly = name.Equals("Game.dll", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
            && (name.StartsWith("Game.", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Colossal.", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Unity.", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("UnityEngine.", StringComparison.OrdinalIgnoreCase));
        if (ProhibitedExtensions.Contains(extension) || gameAssembly)
        {
            throw new EvidenceException(
                "Candidate artifacts must not contain game assemblies, saves, logs, symbols, crash dumps, or opaque archives.");
        }
    }

    private static IEnumerable<string> EnumerateFilesSafely(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count != 0)
        {
            var directory = pending.Pop();
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory)
                         .OrderBy(path => path, StringComparer.Ordinal))
            {
                PathSafety.RejectReparsePoint(entry);
                if (Directory.Exists(entry))
                {
                    pending.Push(entry);
                }
                else if (File.Exists(entry))
                {
                    yield return entry;
                }
            }
        }
    }

    private static void CopyStable(string source, string destination)
    {
        var beforeLength = new FileInfo(source).Length;
        var beforeHash = Hashing.Sha256File(source);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using (var sourceStream = new FileStream(
                   source,
                   FileMode.Open,
                   FileAccess.Read,
                   FileShare.Read,
                   bufferSize: 1024 * 1024,
                   FileOptions.SequentialScan))
        using (var destinationStream = new FileStream(
                   destination,
                   FileMode.CreateNew,
                   FileAccess.Write,
                   FileShare.None,
                   bufferSize: 1024 * 1024,
                   FileOptions.SequentialScan))
        {
            sourceStream.CopyTo(destinationStream);
            destinationStream.Flush(flushToDisk: true);
        }

        var afterInformation = new FileInfo(source);
        var afterHash = Hashing.Sha256File(source);
        var copiedHash = Hashing.Sha256File(destination);
        if (beforeLength != afterInformation.Length
            || !string.Equals(beforeHash, afterHash, StringComparison.Ordinal)
            || !string.Equals(beforeHash, copiedHash, StringComparison.Ordinal))
        {
            throw new EvidenceException("An artifact changed while it was being snapshotted.");
        }
    }
}
