using System.Text;

namespace TaxiStandOrganizer.ReleaseEvidence;

public sealed class GitInspector
{
    private static readonly TimeSpan GitTimeout = TimeSpan.FromMinutes(2);
    private readonly ICommandRunner _runner;

    public GitInspector(ICommandRunner runner)
    {
        _runner = runner;
    }

    public SourceState Capture(string repositoryPath)
    {
        var suppliedPath = Path.GetFullPath(repositoryPath);
        PathSafety.RejectReparsePointsTo(suppliedPath);
        var rootResult = Run(suppliedPath, ["rev-parse", "--show-toplevel"]);
        var root = Path.GetFullPath(rootResult.StandardOutput.Trim());
        PathSafety.RejectReparsePointsTo(root);
        var commit = Run(root, ["rev-parse", "--verify", "HEAD^{commit}"]).StandardOutput.Trim();
        var tree = Run(root, ["rev-parse", "--verify", "HEAD^{tree}"]).StandardOutput.Trim();
        var objectFormat = Run(root, ["rev-parse", "--show-object-format"]).StandardOutput.Trim();
        var dirtyStatus = Run(
            root,
            [
                "status",
                "--porcelain=v2",
                "-z",
                "--untracked-files=all",
                "--ignore-submodules=none",
            ]).StandardOutput;
        var ignoredProjectFiles = Run(
            root,
            [
                "ls-files",
                "--others",
                "--ignored",
                "--exclude-standard",
                "-z",
                "--",
                "src/TaxiStandOrganizer",
                ":(glob)**/Directory.Build.props",
                ":(glob)**/Directory.Build.targets",
                ":(glob)**/Directory.Packages.props",
                ":(glob)**/global.json",
                ":(glob)**/NuGet.config",
                ":(glob)**/*.rsp",
            ]).StandardOutput
            .Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(path => !IsAllowedGeneratedProjectPath(path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();
        var indexFlaggedFiles = Run(root, ["ls-files", "-v", "-z"]).StandardOutput
            .Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(entry => entry.Length < 2 || entry[0] != 'H' || entry[1] != ' ')
            .Select(entry => entry.Length > 2 ? entry[2..] : "<invalid-index-entry>")
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();

        var reference = RunOptional(root, ["symbolic-ref", "--short", "-q", "HEAD"]);
        var upstream = RunOptional(
            root,
            ["rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{upstream}"]);
        var remote = RunOptional(root, ["remote", "get-url", "origin"]);
        var fullStatusBytes = Encoding.UTF8.GetBytes(dirtyStatus);
        return new SourceState
        {
            Commit = commit,
            Tree = tree,
            ObjectFormat = objectFormat,
            Ref = reference.Trim(),
            Upstream = upstream.Trim(),
            RemoteFingerprint = string.IsNullOrWhiteSpace(remote)
                ? string.Empty
                : Hashing.Sha256Text(remote.Trim()),
            Clean = dirtyStatus.Length == 0,
            DirtyStatusSha256 = Hashing.Sha256Text(dirtyStatus),
            StatusPorcelainV2Base64 = Convert.ToBase64String(fullStatusBytes),
            RepositoryRoot = root,
            StatusPorcelainV2Bytes = fullStatusBytes,
            IgnoredProjectFiles = ignoredProjectFiles,
            IndexFlaggedFiles = indexFlaggedFiles,
        };
    }

    private static bool IsAllowedGeneratedProjectPath(string path)
    {
        var normalized = path.Replace('\\', '/');
        return normalized.StartsWith("src/TaxiStandOrganizer/bin/", StringComparison.Ordinal)
            || normalized.StartsWith("src/TaxiStandOrganizer/obj/", StringComparison.Ordinal);
    }

    private CommandResult Run(string repositoryPath, IReadOnlyList<string> arguments)
    {
        var result = _runner.Run(new CommandSpec("git", arguments, repositoryPath, GitTimeout));
        if (result.ExitCode != 0)
        {
            throw new EvidenceException("Git inspection failed; the candidate source state could not be established.");
        }

        return result;
    }

    private string RunOptional(string repositoryPath, IReadOnlyList<string> arguments)
    {
        var result = _runner.Run(new CommandSpec("git", arguments, repositoryPath, GitTimeout));
        return result.ExitCode == 0 ? result.StandardOutput : string.Empty;
    }
}
