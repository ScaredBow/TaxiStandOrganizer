using System.Text.Json;
using TaxiStandOrganizer.ReleaseEvidence;

return ProgramEntry.Run(args);

public static class ProgramEntry
{
    public static int Run(string[] args)
    {
        try
        {
            if (args.Length == 0)
            {
                return Usage("A command is required.");
            }

            var command = args[0];
            var options = CliOptions.Parse(args[1..]);
            var runner = new ProcessCommandRunner();
            var host = new RuntimeHostEnvironment();
            switch (command)
            {
                case "preflight":
                    return RunPreflight(options, runner, host);
                case "capture":
                    return RunCapture(options, runner, host);
                case "attach":
                    return RunAttach(options);
                case "verify":
                    return RunVerify(options);
                case "init-matrix":
                    return RunInitMatrix(options);
                case "gate":
                    return RunGate(options);
                default:
                    return Usage("Unknown command.");
            }
        }
        catch (EvidenceException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine("Evidence operation failed safely without emitting a private filesystem path.");
            return 1;
        }
    }

    private static int RunPreflight(
        CliOptions options,
        ICommandRunner runner,
        IHostEnvironment host)
    {
        options.RequireOnly("repo", "toolchain-version");
        var result = new PreflightService(runner, host).Run(
            options.RequiredSingle("repo"),
            options.OptionalSingle("toolchain-version") ?? string.Empty);
        var summary = new
        {
            status = result.Success ? "passed" : "blocked",
            result.Source.Commit,
            result.Source.Tree,
            result.Source.Clean,
            result.Source.DirtyStatusSha256,
            result.ImportsValid,
            result.ProjectTargetGameBuild,
            result.ProjectModVersion,
            toolPathFingerprint = result.Toolchain?.ToolPathFingerprint ?? string.Empty,
            modPropsSha256 = result.Toolchain?.ModProps.Sha256 ?? string.Empty,
            modTargetsSha256 = result.Toolchain?.ModTargets.Sha256 ?? string.Empty,
            errors = result.Errors,
        };
        Console.WriteLine(JsonSerializer.Serialize(summary, JsonFiles.Options));
        return result.Success ? 0 : 1;
    }

    private static int RunCapture(
        CliOptions options,
        ICommandRunner runner,
        IHostEnvironment host)
    {
        options.RequireOnly("repo", "output", "game-build", "toolchain-version", "artifact");
        var manifest = new CaptureService(runner, host).Capture(new CaptureOptions
        {
            RepositoryPath = options.RequiredSingle("repo"),
            OutputPath = options.RequiredSingle("output"),
            GameBuild = options.RequiredSingle("game-build"),
            ToolchainVersion = options.RequiredSingle("toolchain-version"),
            ArtifactPaths = options.RequiredMany("artifact"),
        });
        Console.WriteLine($"captured {manifest.CandidateId} as built_unverified");
        return 0;
    }

    private static int RunAttach(CliOptions options)
    {
        options.RequireOnly("bundle", "id", "role", "file");
        new AttachService().Attach(
            options.RequiredSingle("bundle"),
            options.RequiredSingle("id"),
            options.RequiredSingle("role"),
            options.RequiredSingle("file"));
        Console.WriteLine("attached");
        return 0;
    }

    private static int RunVerify(CliOptions options)
    {
        options.RequireOnly("bundle");
        new VerifyService().Verify(options.RequiredSingle("bundle"));
        Console.WriteLine("verified");
        return 0;
    }

    private static int RunInitMatrix(CliOptions options)
    {
        options.RequireOnly("bundle", "definition", "output");
        new MatrixInitializationService().Initialize(
            options.RequiredSingle("bundle"),
            options.RequiredSingle("definition"),
            options.RequiredSingle("output"));
        Console.WriteLine("initialized_not_run_matrix");
        return 0;
    }

    private static int RunGate(CliOptions options)
    {
        options.RequireOnly("bundle", "definition", "matrix");
        var result = new GateService().Evaluate(
            options.RequiredSingle("bundle"),
            options.RequiredSingle("definition"),
            options.RequiredSingle("matrix"));
        if (!result.Eligible)
        {
            foreach (var error in result.Errors)
            {
                Console.Error.WriteLine(error);
            }

            return 1;
        }

        Console.WriteLine("eligible_for_maintainer_review");
        return 0;
    }

    private static int Usage(string error)
    {
        Console.Error.WriteLine(error);
        Console.Error.WriteLine(
            "Commands: preflight --repo PATH; capture --repo PATH --output PATH --game-build VERSION "
            + "--toolchain-version VERSION --artifact PATH [...]; attach --bundle PATH --id ID --role ROLE "
            + "--file PATH; verify --bundle PATH; init-matrix --bundle PATH --definition PATH --output PATH; "
            + "gate --bundle PATH --definition PATH --matrix PATH");
        return 2;
    }
}

public sealed class CliOptions
{
    private readonly Dictionary<string, List<string>> _values = new(StringComparer.Ordinal);

    public static CliOptions Parse(IReadOnlyList<string> arguments)
    {
        var result = new CliOptions();
        for (var index = 0; index < arguments.Count; index += 2)
        {
            var name = arguments[index];
            if (!name.StartsWith("--", StringComparison.Ordinal)
                || name.Length == 2
                || index + 1 >= arguments.Count)
            {
                throw new EvidenceException("Every command option must use '--name value' form.");
            }

            name = name[2..];
            if (!result._values.TryGetValue(name, out var values))
            {
                values = [];
                result._values.Add(name, values);
            }

            values.Add(arguments[index + 1]);
        }

        return result;
    }

    public string RequiredSingle(string name)
    {
        if (!_values.TryGetValue(name, out var values) || values.Count != 1 || string.IsNullOrWhiteSpace(values[0]))
        {
            throw new EvidenceException($"Exactly one non-empty --{name} value is required.");
        }

        return values[0];
    }

    public string? OptionalSingle(string name)
    {
        if (!_values.TryGetValue(name, out var values))
        {
            return null;
        }

        if (values.Count != 1)
        {
            throw new EvidenceException($"At most one --{name} value is accepted.");
        }

        return values[0];
    }

    public List<string> RequiredMany(string name)
    {
        if (!_values.TryGetValue(name, out var values)
            || values.Count == 0
            || values.Any(string.IsNullOrWhiteSpace))
        {
            throw new EvidenceException($"At least one non-empty --{name} value is required.");
        }

        return [.. values];
    }

    public void RequireOnly(params string[] allowedNames)
    {
        var allowed = allowedNames.ToHashSet(StringComparer.Ordinal);
        var unknown = _values.Keys.Where(key => !allowed.Contains(key)).OrderBy(key => key).ToList();
        if (unknown.Count != 0)
        {
            throw new EvidenceException($"Unsupported option: --{unknown[0]}. Arbitrary build options are not accepted.");
        }
    }
}
