using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TaxiStandOrganizer.ReleaseEvidence;

public sealed class RuntimeHostEnvironment : IHostEnvironment
{
    public bool IsWindows => OperatingSystem.IsWindows();

    public string? GetUserEnvironmentVariable(string name)
    {
        if (!IsWindows)
        {
            return null;
        }

        return Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
    }

    public string? UserProfileDirectory => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
}

public sealed class ProcessCommandRunner : ICommandRunner
{
    public CommandResult Run(CommandSpec command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var startInfo = new ProcessStartInfo
        {
            FileName = command.FileName,
            WorkingDirectory = command.WorkingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        foreach (var argument in command.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var started = DateTimeOffset.UtcNow;
        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                throw new EvidenceException($"Could not start required command '{command.FileName}'.");
            }
        }
        catch (Exception exception) when (exception is not EvidenceException)
        {
            throw new EvidenceException($"Could not start required command '{command.FileName}': {exception.Message}");
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var cancellation = new CancellationTokenSource(command.Timeout);
        try
        {
            process.WaitForExitAsync(cancellation.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }

            throw new EvidenceException($"Required command '{command.FileName}' timed out.");
        }

        var stdout = stdoutTask.GetAwaiter().GetResult();
        var stderr = stderrTask.GetAwaiter().GetResult();
        return new CommandResult(
            process.ExitCode,
            stdout,
            stderr,
            started,
            DateTimeOffset.UtcNow);
    }
}

public static class Hashing
{
    public static string Sha256File(string path)
    {
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1024 * 1024,
            FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static string Sha256Bytes(ReadOnlySpan<byte> content)
    {
        return Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
    }

    public static string Sha256Text(string content)
    {
        return Sha256Bytes(Encoding.UTF8.GetBytes(content));
    }
}

public static class JsonFiles
{
    private const long DefaultMaximumBytes = 8L * 1024L * 1024L;
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true,
    };

    public static T Read<T>(string path)
    {
        try
        {
            var content = AtomicFiles.ReadUtf8Bounded(path, MaximumBytesFor<T>());
            var value = JsonSerializer.Deserialize<T>(content, Options);
            return value ?? throw new EvidenceException("JSON input was empty.");
        }
        catch (EvidenceException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException
                                          or JsonException
                                          or UnauthorizedAccessException
                                          or DecoderFallbackException)
        {
            throw new EvidenceException("Could not read or parse structured evidence safely.");
        }
    }

    public static void Write<T>(string path, T value)
    {
        var content = JsonSerializer.Serialize(value, Options) + Environment.NewLine;
        AtomicFiles.WriteAllText(path, content);
    }

    private static long MaximumBytesFor<T>()
    {
        return typeof(T) == typeof(RuntimeIdentityEvidence)
            ? 64L * 1024L
            : typeof(T) == typeof(MatrixDefinition)
                ? 512L * 1024L
                : typeof(T) == typeof(MatrixResults)
                    ? 4L * 1024L * 1024L
                    : DefaultMaximumBytes;
    }
}

public static class AtomicFiles
{
    public static string ReadUtf8Bounded(string path, long maximumBytes)
    {
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            FileOptions.SequentialScan);
        if (stream.Length > maximumBytes || stream.Length > int.MaxValue)
        {
            throw new EvidenceException("Structured UTF-8 input exceeds its accepted size limit.");
        }

        var bytes = new byte[(int)stream.Length];
        var offset = 0;
        while (offset < bytes.Length)
        {
            var read = stream.Read(bytes, offset, bytes.Length - offset);
            if (read == 0)
            {
                throw new EvidenceException("Structured UTF-8 input changed or ended while it was being read.");
            }

            offset += read;
        }

        if (stream.ReadByte() != -1)
        {
            throw new EvidenceException(
                "Structured UTF-8 input changed or exceeded its accepted size limit while being read.");
        }

        ReadOnlySpan<byte> content = bytes;
        if (content.Length >= 3
            && content[0] == 0xEF
            && content[1] == 0xBB
            && content[2] == 0xBF)
        {
            content = content[3..];
        }

        return new UTF8Encoding(
            encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true).GetString(content);
    }

    public static void WriteAllText(string path, string content)
    {
        WriteAllBytes(path, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content));
    }

    public static void WriteAllBytes(string path, ReadOnlySpan<byte> content)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new EvidenceException("An atomic evidence path has no parent directory.");
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 64 * 1024,
                       FileOptions.WriteThrough))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    public static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}

public static class PrivacyRedactor
{
    public static string Redact(
        string value,
        params (string? Path, string Token)[] privatePaths)
    {
        var replacements = new List<(string Value, string Token)>();
        foreach (var privatePath in privatePaths)
        {
            var path = privatePath.Path;
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            var full = Path.GetFullPath(path);
            replacements.Add((full, privatePath.Token));
            replacements.Add((full.Replace('\\', '/'), privatePath.Token));
            replacements.Add((full.Replace('/', '\\'), privatePath.Token));
        }

        var result = value;
        foreach (var replacement in replacements
                     .DistinctBy(entry => entry.Value, StringComparer.OrdinalIgnoreCase)
                     .OrderByDescending(entry => entry.Value.Length))
        {
            result = result.Replace(
                replacement.Value,
                replacement.Token,
                StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }
}

public static class AttachmentPrivacy
{
    private const long MaximumAttachmentBytes = 64L * 1024L * 1024L;

    private static readonly HashSet<string> RuntimeAttachmentRoles = new(StringComparer.Ordinal)
    {
        "RuntimeIdentity",
        "PlayerLog",
        "ModdingLog",
        "FerryTerminalMetrics",
        "TrainTerminusMetrics",
        "PerformanceMetrics",
    };

    private static readonly HashSet<string> AcceptedRoles = new(StringComparer.Ordinal)
    {
        "BuildStdout",
        "BuildStderr",
        "MatrixResults",
    };

    public static bool IsRuntimeAttachmentRole(string? role)
    {
        return role is not null && RuntimeAttachmentRoles.Contains(role);
    }

    public static bool IsAttachableEvidenceRole(string? role)
    {
        return IsRuntimeAttachmentRole(role)
            || string.Equals(role, "MatrixResults", StringComparison.Ordinal);
    }

    private static readonly Regex PersonalPathPattern = new(
        "(?:[A-Z]:[\\\\/]+Users[\\\\/]+[^\\\\/\\s\"']+|/(?:Users|home)/[^/\\s\"']+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex EncodedPersonalPathPattern = new(
        "(?:[A-Z]%3A%5CUsers%5C|%2F(?:Users|home)%2F)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SecretPattern = new(
        "(?:github_pat_[A-Za-z0-9_]{20,}|gh[pousr]_[A-Za-z0-9]{20,}|Bearer\\s+[A-Za-z0-9._~+/=-]{12,}|-----BEGIN [A-Z ]*PRIVATE KEY-----|AKIA[0-9A-Z]{16})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static void Validate(string role, string path)
    {
        if (!AcceptedRoles.Contains(role) && !RuntimeAttachmentRoles.Contains(role))
        {
            throw new EvidenceException("The attachment role is not accepted by the sanitized release-evidence schema.");
        }

        string content;
        try
        {
            content = AtomicFiles.ReadUtf8Bounded(path, MaximumAttachmentBytes);
        }
        catch (DecoderFallbackException)
        {
            throw new EvidenceException("Runtime attachments must be sanitized UTF-8 text, JSON, or CSV.");
        }

        if (content.Contains('\0')
            || PersonalPathPattern.IsMatch(content)
            || EncodedPersonalPathPattern.IsMatch(content)
            || SecretPattern.IsMatch(content))
        {
            throw new EvidenceException(
                "The runtime attachment appears to contain a personal path or secret; attach a sanitized copy instead.");
        }
    }
}

public static class PathSafety
{
    public static bool IsSafeLabel(string? value, int maximumLength = 128)
    {
        return value is not null
            && value.Length is > 0
            && value.Length <= maximumLength
            && string.Equals(value, value.Trim(), StringComparison.Ordinal)
            && char.IsLetterOrDigit(value[0])
            && value.All(character => char.IsLetterOrDigit(character)
                || character is '.' or '_' or '+' or '-' or '(' or ')' or ' ');
    }

    public static string NormalizeRelative(string path)
    {
        var normalized = path.Replace('\\', '/');
        if (Path.IsPathRooted(path)
            || string.IsNullOrWhiteSpace(normalized)
            || normalized == ".."
            || normalized.StartsWith("../", StringComparison.Ordinal)
            || normalized.Contains("/../", StringComparison.Ordinal)
            || normalized.Any(char.IsControl)
            || normalized.Split('/').Any(segment => segment is "" or "." or ".."))
        {
            throw new EvidenceException("Evidence manifest contains an unsafe path.");
        }

        return normalized;
    }

    public static string SafeName(string name)
    {
        var characters = name.Select(character =>
                char.IsLetterOrDigit(character) || character is '.' or '-' or '_'
                    ? character
                    : '_')
            .ToArray();
        var safe = new string(characters).Trim('.');
        if (string.IsNullOrWhiteSpace(safe))
        {
            safe = "evidence";
        }

        return safe.Length <= 80 ? safe : safe[..80];
    }

    public static bool IsWithin(string candidate, string parent)
    {
        var candidateFull = Path.GetFullPath(candidate)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parentFull = Path.GetFullPath(parent)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        return candidateFull.Equals(parentFull, comparison)
               || candidateFull.StartsWith(parentFull + Path.DirectorySeparatorChar, comparison)
               || candidateFull.StartsWith(parentFull + Path.AltDirectorySeparatorChar, comparison);
    }

    public static void RejectReparsePoint(string path)
    {
        var attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new EvidenceException("Reparse points and symbolic links are not accepted as release evidence inputs.");
        }
    }

    public static void RejectReparsePointsTo(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root))
        {
            throw new EvidenceException("A release-evidence path has no trusted filesystem root.");
        }

        if (File.Exists(root) || Directory.Exists(root))
        {
            RejectReparsePoint(root);
        }

        var relative = Path.GetRelativePath(root, full);
        var current = root;
        var segmentNumber = 0;
        // Bind the separators to an explicitly typed local first. Passing the
        // collection expression straight into Split is ambiguous between the
        // char[] and string overloads on .NET SDK 8.0.1xx compilers, so the
        // project built only on the newer SDK that CI happens to resolve.
        char[] separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];
        foreach (var segment in relative.Split(separators, StringSplitOptions.RemoveEmptyEntries))
        {
            segmentNumber++;
            current = Path.Combine(current, segment);
            if (File.Exists(current) || Directory.Exists(current))
            {
                // Some Unix-like hosts expose top-level compatibility links.
                // Treat the first filesystem segment as part of the platform root,
                // then reject every caller-controlled link below that anchor.
                if (OperatingSystem.IsWindows() || segmentNumber > 1)
                {
                    RejectReparsePoint(current);
                }
            }
        }
    }

    public static void RejectReparsePointsBetween(string root, string target)
    {
        var rootFull = Path.GetFullPath(root);
        var targetFull = Path.GetFullPath(target);
        if (!IsWithin(targetFull, rootFull))
        {
            throw new EvidenceException("Evidence path escapes its trusted root.");
        }

        RejectReparsePoint(rootFull);
        var relative = Path.GetRelativePath(rootFull, targetFull);
        var current = rootFull;
        // Bind the separators to an explicitly typed local first. Passing the
        // collection expression straight into Split is ambiguous between the
        // char[] and string overloads on .NET SDK 8.0.1xx compilers, so the
        // project built only on the newer SDK that CI happens to resolve.
        char[] separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];
        foreach (var segment in relative.Split(separators, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if (File.Exists(current) || Directory.Exists(current))
            {
                RejectReparsePoint(current);
            }
        }
    }
}
