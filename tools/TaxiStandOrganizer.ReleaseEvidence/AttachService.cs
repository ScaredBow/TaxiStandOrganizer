using System.Text.RegularExpressions;

namespace TaxiStandOrganizer.ReleaseEvidence;

public sealed partial class AttachService
{
    private readonly VerifyService _verify = new();

    public EvidenceManifest Attach(
        string bundlePath,
        string id,
        string role,
        string explicitFilePath)
    {
        if (!SafeIdentifier().IsMatch(id) || !SafeIdentifier().IsMatch(role))
        {
            throw new EvidenceException("Attachment IDs and roles must use only letters, digits, period, underscore, or hyphen.");
        }

        if (!AttachmentPrivacy.IsAttachableEvidenceRole(role))
        {
            throw new EvidenceException("Only a documented sanitized release-evidence role may be attached.");
        }

        var root = Path.GetFullPath(bundlePath);
        var source = Path.GetFullPath(explicitFilePath);
        if (!File.Exists(source))
        {
            throw new EvidenceException("The explicit attachment file does not exist.");
        }

        if (PathSafety.IsWithin(source, root))
        {
            throw new EvidenceException("The explicit attachment source must be outside the evidence bundle.");
        }

        PathSafety.RejectReparsePointsTo(source);
        var manifest = _verify.Verify(root);
        if (manifest.Files.Count >= 4096)
        {
            throw new EvidenceException("The evidence bundle has reached its maximum file-record count.");
        }

        if (manifest.Files.Any(file => string.Equals(file.Id, id, StringComparison.Ordinal)))
        {
            throw new EvidenceException("The attachment evidence ID already exists.");
        }

        var extension = role is "RuntimeIdentity" or "MatrixResults" ? ".json" : ".txt";
        var relative = $"attachments/{PathSafety.SafeName(id)}{extension}";
        if (manifest.Files.Any(file => string.Equals(
                file.Path,
                relative,
                StringComparison.OrdinalIgnoreCase)))
        {
            throw new EvidenceException("The attachment destination would collide with an existing evidence path.");
        }

        var destination = EvidenceBundle.ResolveBundlePath(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var integrityBackups = EvidenceBundle.IntegrityPaths(root)
            .ToDictionary(path => path, File.ReadAllBytes, StringComparer.OrdinalIgnoreCase);
        try
        {
            CopyStable(source, destination);
            AttachmentPrivacy.Validate(role, destination);
            manifest.Files.Add(EvidenceBundle.RecordFile(root, id, role, relative));
            EvidenceBundle.Write(root, manifest);
        }
        catch
        {
            AtomicFiles.TryDelete(destination);
            foreach (var backup in integrityBackups)
            {
                try
                {
                    AtomicFiles.WriteAllBytes(backup.Key, backup.Value);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Verification remains fail-closed if recovery itself is
                    // interrupted or the filesystem becomes unavailable.
                }
            }

            throw;
        }
        return manifest;
    }

    private static void CopyStable(string source, string destination)
    {
        var beforeHash = Hashing.Sha256File(source);
        var beforeLength = new FileInfo(source).Length;
        using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            input.CopyTo(output);
            output.Flush(flushToDisk: true);
        }

        var afterHash = Hashing.Sha256File(source);
        var destinationHash = Hashing.Sha256File(destination);
        if (beforeLength != new FileInfo(source).Length
            || !string.Equals(beforeHash, afterHash, StringComparison.Ordinal)
            || !string.Equals(beforeHash, destinationHash, StringComparison.Ordinal))
        {
            throw new EvidenceException("An attachment changed while it was being snapshotted.");
        }
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeIdentifier();
}
