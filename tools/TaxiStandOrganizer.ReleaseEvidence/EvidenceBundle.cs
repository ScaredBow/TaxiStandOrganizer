namespace TaxiStandOrganizer.ReleaseEvidence;

public static class EvidenceBundle
{
    public const string ManifestFileName = "manifest.json";
    public const string ManifestHashFileName = "manifest.sha256";
    public const string SumsFileName = "SHA256SUMS";

    public static IReadOnlyList<string> IntegrityPaths(string bundlePath)
    {
        return
        [
            Path.Combine(bundlePath, ManifestFileName),
            Path.Combine(bundlePath, ManifestHashFileName),
            Path.Combine(bundlePath, SumsFileName),
        ];
    }

    public static EvidenceManifest ReadManifest(string bundlePath)
    {
        return JsonFiles.Read<EvidenceManifest>(Path.Combine(bundlePath, ManifestFileName));
    }

    public static void Write(string bundlePath, EvidenceManifest manifest)
    {
        ValidateRecordUniqueness(manifest.Files);
        manifest.ArtifactSetSha256 = CalculateArtifactSetSha256(manifest.Files);
        WriteSums(bundlePath, manifest.Files);

        var manifestPath = Path.Combine(bundlePath, ManifestFileName);
        JsonFiles.Write(manifestPath, manifest);
        var manifestHash = Hashing.Sha256File(manifestPath);
        AtomicFiles.WriteAllText(
            Path.Combine(bundlePath, ManifestHashFileName),
            $"{manifestHash}  {ManifestFileName}{Environment.NewLine}");
    }

    public static string CalculateArtifactSetSha256(IEnumerable<EvidenceFileRecord> files)
    {
        var content = string.Join(
            "\n",
            files.Where(file => file.Role == "CandidateArtifact")
                .OrderBy(file => file.Path, StringComparer.Ordinal)
                .Select(file => $"{file.Id}\0{file.Path}\0{file.Length}\0{file.Sha256}"));
        return Hashing.Sha256Text(content);
    }

    public static EvidenceFileRecord RecordFile(
        string bundlePath,
        string id,
        string role,
        string relativePath)
    {
        var safeRelative = PathSafety.NormalizeRelative(relativePath);
        var fullPath = ResolveBundlePath(bundlePath, safeRelative);
        var information = new FileInfo(fullPath);
        if (!information.Exists)
        {
            throw new EvidenceException("An expected evidence file is missing.");
        }

        PathSafety.RejectReparsePoint(fullPath);
        return new EvidenceFileRecord
        {
            Id = id,
            Role = role,
            Path = safeRelative,
            Length = information.Length,
            Sha256 = Hashing.Sha256File(fullPath),
        };
    }

    public static string ResolveBundlePath(string bundlePath, string relativePath)
    {
        var safeRelative = PathSafety.NormalizeRelative(relativePath);
        var root = Path.GetFullPath(bundlePath);
        var full = Path.GetFullPath(Path.Combine(
            root,
            safeRelative.Replace('/', Path.DirectorySeparatorChar)));
        if (!PathSafety.IsWithin(full, root))
        {
            throw new EvidenceException("Evidence manifest path escapes its bundle.");
        }

        if (Directory.Exists(root))
        {
            PathSafety.RejectReparsePointsBetween(root, full);
        }

        return full;
    }

    private static void WriteSums(string bundlePath, IEnumerable<EvidenceFileRecord> files)
    {
        var content = string.Join(
            "\n",
            files.OrderBy(file => file.Path, StringComparer.Ordinal)
                .Select(file => $"{file.Sha256}  {file.Path}"));
        if (content.Length != 0)
        {
            content += "\n";
        }

        AtomicFiles.WriteAllText(
            Path.Combine(bundlePath, SumsFileName),
            content);
    }

    private static void ValidateRecordUniqueness(IEnumerable<EvidenceFileRecord> files)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            if (!ids.Add(file.Id))
            {
                throw new EvidenceException("Evidence IDs must be unique.");
            }

            var path = PathSafety.NormalizeRelative(file.Path);
            if (!paths.Add(path))
            {
                throw new EvidenceException("Evidence paths must be unique, including case-insensitive collisions.");
            }
        }
    }
}
