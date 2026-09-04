using System.Xml.Linq;

namespace TaxiStandOrganizer.ReleaseEvidence;

public sealed class PreflightService
{
    public const string ProjectRelativePath = "src/TaxiStandOrganizer/TaxiStandOrganizer.csproj";
    public const string MatrixDefinitionRelativePath = "evidence/acceptance-matrix.definition.json";

    public const string ExpectedPropsImport =
        "$([System.Environment]::GetEnvironmentVariable('CSII_TOOLPATH', 'EnvironmentVariableTarget.User'))\\Mod.props";

    public const string ExpectedTargetsImport =
        "$([System.Environment]::GetEnvironmentVariable('CSII_TOOLPATH', 'EnvironmentVariableTarget.User'))\\Mod.targets";

    private readonly GitInspector _git;
    private readonly IHostEnvironment _host;

    public PreflightService(ICommandRunner runner, IHostEnvironment host)
    {
        _git = new GitInspector(runner);
        _host = host;
    }

    public PreflightResult Run(string repositoryPath, string operatorAttestedToolchainVersion = "")
    {
        var result = new PreflightResult();
        try
        {
            result.Source = _git.Capture(repositoryPath);
        }
        catch (EvidenceException exception)
        {
            result.Errors.Add(exception.Message);
            return result;
        }

        if (!result.Source.Clean)
        {
            result.Errors.Add("The candidate repository is dirty; staged, unstaged, untracked, conflicted, or submodule changes are not permitted.");
        }

        if (result.Source.IgnoredProjectFiles.Count != 0)
        {
            result.Errors.Add(
                "Ignored files exist under the game project outside bin/obj; hidden build inputs are not permitted.");
        }

        if (result.Source.IndexFlaggedFiles.Count != 0)
        {
            result.Errors.Add(
                "Tracked files use assume-unchanged, skip-worktree, or another nonstandard index flag; exact source verification is not possible.");
        }

        RejectExternalBuildConfiguration(result.Source.RepositoryRoot, result.Errors);

        var projectPath = Path.Combine(
            result.Source.RepositoryRoot,
            ProjectRelativePath.Replace('/', Path.DirectorySeparatorChar));
        result.ImportsValid = ValidateProject(
            projectPath,
            result.Errors,
            out string projectTargetGameBuild,
            out string projectModVersion);
        result.ProjectTargetGameBuild = projectTargetGameBuild;
        result.ProjectModVersion = projectModVersion;

        var matrixDefinitionPath = Path.Combine(
            result.Source.RepositoryRoot,
            MatrixDefinitionRelativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(matrixDefinitionPath))
        {
            result.Errors.Add("The source-controlled acceptance matrix definition is missing.");
        }

        if (!_host.IsWindows)
        {
            result.Errors.Add("The official-toolchain preflight and candidate build require Windows.");
            return result;
        }

        var configured = _host.GetUserEnvironmentVariable("CSII_TOOLPATH");
        if (string.IsNullOrWhiteSpace(configured))
        {
            result.Errors.Add("The user-level CSII_TOOLPATH value is missing or empty.");
            return result;
        }

        string toolPath;
        try
        {
            if (!Path.IsPathRooted(configured))
            {
                result.Errors.Add("The user-level CSII_TOOLPATH value must be an absolute directory path.");
                return result;
            }

            toolPath = Path.GetFullPath(configured);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            result.Errors.Add("The user-level CSII_TOOLPATH value is not a valid absolute directory path.");
            return result;
        }

        if (!Directory.Exists(toolPath))
        {
            result.Errors.Add("The directory named by the user-level CSII_TOOLPATH value does not exist.");
            return result;
        }

        try
        {
            PathSafety.RejectReparsePointsTo(toolPath);
        }
        catch (EvidenceException exception)
        {
            result.Errors.Add(exception.Message);
            return result;
        }

        var props = InspectToolchainFile(toolPath, "Mod.props", result.Errors);
        var targets = InspectToolchainFile(toolPath, "Mod.targets", result.Errors);
        if (props is not null && targets is not null)
        {
            result.Toolchain = new ToolchainEvidence
            {
                ToolPathFingerprint = Hashing.Sha256Text(NormalizePathForFingerprint(toolPath)),
                OperatorAttestedVersion = operatorAttestedToolchainVersion,
                ModProps = props,
                ModTargets = targets,
                FullPath = toolPath,
            };
        }

        return result;
    }

    private static bool ValidateProject(
        string projectPath,
        List<string> errors,
        out string targetGameBuild,
        out string modVersion)
    {
        targetGameBuild = string.Empty;
        modVersion = string.Empty;
        XDocument document;
        try
        {
            document = XDocument.Load(projectPath, LoadOptions.PreserveWhitespace);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            errors.Add("The game project could not be read or parsed for exact import validation.");
            return false;
        }

        var imports = document
            .Descendants()
            .Where(element => element.Name.LocalName == "Import")
            .ToList();
        var expected = new HashSet<string>(StringComparer.Ordinal)
        {
            ExpectedPropsImport,
            ExpectedTargetsImport,
        };

        if (imports.Count != 2)
        {
            errors.Add("The game project must contain exactly the two reviewed Mod.props and Mod.targets imports.");
            return false;
        }

        foreach (var import in imports)
        {
            var project = import.Attribute("Project")?.Value;
            var condition = import.Attribute("Condition")?.Value;
            if (project is null || !expected.Remove(project))
            {
                errors.Add("The game project contains an unexpected MSBuild import.");
                return false;
            }

            if (!string.IsNullOrWhiteSpace(condition)
                || import.Ancestors().Any(element =>
                    !string.IsNullOrWhiteSpace(element.Attribute("Condition")?.Value)))
            {
                errors.Add("The reviewed Mod.props and Mod.targets imports must be unconditional.");
                return false;
            }
        }

        if (expected.Count != 0)
        {
            errors.Add("The exact user-level Mod.props or Mod.targets import is missing.");
            return false;
        }

        var targetElements = document
            .Descendants()
            .Where(element => element.Name.LocalName == "CitiesSkylinesGameVersion")
            .ToList();
        if (targetElements.Count != 1
            || targetElements[0].Ancestors().Any(element =>
                !string.IsNullOrWhiteSpace(element.Attribute("Condition")?.Value))
            || !string.IsNullOrWhiteSpace(targetElements[0].Attribute("Condition")?.Value)
            || string.IsNullOrWhiteSpace(targetElements[0].Value))
        {
            errors.Add("The game project must declare one unconditional non-empty CitiesSkylinesGameVersion.");
            return false;
        }

        targetGameBuild = targetElements[0].Value.Trim();

        var versionElements = document
            .Descendants()
            .Where(element => element.Name.LocalName == "Version")
            .ToList();
        if (versionElements.Count != 1
            || versionElements[0].Ancestors().Any(element =>
                !string.IsNullOrWhiteSpace(element.Attribute("Condition")?.Value))
            || !string.IsNullOrWhiteSpace(versionElements[0].Attribute("Condition")?.Value)
            || string.IsNullOrWhiteSpace(versionElements[0].Value))
        {
            errors.Add("The game project must declare one unconditional non-empty Version.");
            return false;
        }

        modVersion = versionElements[0].Value.Trim();

        return true;
    }

    private static ToolchainFileEvidence? InspectToolchainFile(
        string toolPath,
        string fileName,
        List<string> errors)
    {
        var path = Path.Combine(toolPath, fileName);
        if (!File.Exists(path))
        {
            errors.Add($"{fileName} is missing under the user-level CSII_TOOLPATH directory.");
            return null;
        }

        try
        {
            PathSafety.RejectReparsePointsTo(path);
            var information = new FileInfo(path);
            if (information.Length == 0)
            {
                errors.Add($"{fileName} is empty and cannot be accepted as an official-toolchain input.");
                return null;
            }

            return new ToolchainFileEvidence
            {
                Name = fileName,
                Length = information.Length,
                Sha256 = Hashing.Sha256File(path),
                FullPath = path,
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or EvidenceException)
        {
            errors.Add($"{fileName} could not be read safely: {exception.Message}");
            return null;
        }
    }

    private static string NormalizePathForFingerprint(string path)
    {
        return Path.GetFullPath(path)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Replace('\\', '/')
            .ToUpperInvariant();
    }

    private static void RejectExternalBuildConfiguration(
        string repositoryRoot,
        List<string> errors)
    {
        string[] names =
        [
            "Directory.Build.props",
            "Directory.Build.targets",
            "Directory.Packages.props",
            "global.json",
            "NuGet.config",
            "dotnet.rsp",
            "MSBuild.rsp",
        ];
        DirectoryInfo? directory = Directory.GetParent(repositoryRoot);
        while (directory is not null)
        {
            if (names.Any(name => File.Exists(Path.Combine(directory.FullName, name))))
            {
                errors.Add(
                    "An untracked build/SDK configuration file exists above the repository and could change the candidate build.");
                return;
            }

            directory = directory.Parent;
        }
    }
}
