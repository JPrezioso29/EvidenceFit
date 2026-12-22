using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using EvidenceFit.App.Contracts;
using EvidenceFit.App.Services;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Stores;
using EvidenceFit.Infrastructure.Stores.Local;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EvidenceFit.App.Bridge;

/// <summary>One answer, shaped like an HTTP response so the screens' <c>request()</c> treats it the same (client.ts RawResponse).</summary>
public sealed record BridgeResponse(int Status, string StatusText, string Body);

/// <summary>
/// The Android app's stand-in for the desktop app's ASP.NET Core controllers (ADR-024). The screens call
/// <c>window.HybridWebView.InvokeDotNet('Request', [method, path, body])</c>; this class takes the same method, path
/// and JSON body, runs the same shared service (EvidenceFit.App/Services) and answers with the same status code
/// and JSON, so not one screen needs to know which app it is in.
///
/// Read it as a list of routes: each line maps one controller action to its service call. Every route is checked
/// against the paths client.ts uses by RequestRouterTests.EveryClientPathHasARoute. Like the desktop app:
/// <list type="bullet">
///   <item>request bodies are validated from their attributes first (400 with the errors);</item>
///   <item>any route with a {userId} answers 404 unless that profile exists on this device;</item>
///   <item>exceptions become the same problem responses as ApiExceptionHandler's;</item>
///   <item>the developer's /admin routes do not exist (evidence is edited only in the workbench).</item>
/// </list>
/// </summary>
public sealed class AppRequestRouter
{
    /// <summary>The JSON the controllers write: camelCase, enums as names (EvidenceFitApp.cs).</summary>
    public static readonly JsonSerializerOptions Json = CreateJson();

    private readonly IServiceProvider _services;
    private readonly IAppShell _shell;
    private readonly ILogger<AppRequestRouter> _log;
    private readonly List<Route> _routes;

    public AppRequestRouter(IServiceProvider services, IAppShell shell, ILogger<AppRequestRouter> log)
    {
        _services = services;
        _shell = shell;
        _log = log;
        _routes = BuildRoutes();
    }

    /// <summary>The method and path template of every route, for the test that compares them with client.ts.</summary>
    public IEnumerable<(string Method, string Template)> Routes => _routes.Select(r => (r.Method, r.Template));

    private List<Route> BuildRoutes() =>
    [
        // ----- Your data (desktop: AccountController) -----
        // isDesktopApp is true: like the desktop window, the app has no address bar, so links open in the browser.
        new Route("GET", "account/me", _ => Task.FromResult(Ok(new { id = LocalOwner.Id, isAdmin = false, isDesktopApp = true }))),
        new Route("GET", "account/data", async c => Ok(await c.Get<DataService>().InfoAsync(c.Ct))),
        new Route("GET", "account/settings", async c => Ok(await c.Get<DataService>().SettingsAsync(c.Ct))),
        new Route("PATCH", "account/settings", async c =>
        {
            var (settings, error) = await c.Get<DataService>().UpdateSettingsAsync(c.Body<SettingsInput>(), c.Ct);
            return settings is null ? ValidationProblem(error) : Ok(settings);
        }).WithBody<SettingsInput>(),
        // Backup and restore are not routes on the phone: they use the share sheet and file picker (MainPage.xaml.cs).

        // ----- Links and licences (desktop: ShellController, LicensesController) -----
        new Route("POST", "shell/open", async c =>
        {
            var url = c.Body<OpenLinkRequest>().Url;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
                return Problem(400, "Only web addresses (http or https) can be opened.");
            await _shell.OpenLinkAsync(uri);
            return NoContent();
        }).WithBody<OpenLinkRequest>(),
        new Route("GET", "licenses", async _ =>
            await _shell.ReadPackagedTextAsync("licenses/index.json") is { } index
                ? new BridgeResponse(200, "OK", index)
                : Problem(500, "The licences folder is missing from this build.")),
        new Route("GET", "licenses/{name}", async c =>
        {
            var name = c.Value("name");
            var index = await _shell.ReadPackagedTextAsync("licenses/index.json");
            if (index is null || !LicenseNames(index).Contains(name)) return Problem(404, "Not found");
            var path = name is "Apache-2.0.txt" or "NOTICE.txt" ? $"licenses/{name}" : $"licenses/texts/{name}";
            return await _shell.ReadPackagedTextAsync(path) is { } text ? new BridgeResponse(200, "OK", text) : Problem(404, "Not found");
        }),

        // ----- Profiles (desktop: ProfilesController) -----
        new Route("GET", "profiles", async c => Ok(await c.Get<ProfileService>().ListAsync(LocalOwner.Id, c.Ct))),
        new Route("POST", "profiles", async c =>
        {
            var (profile, error) = await c.Get<ProfileService>().CreateAsync(LocalOwner.Id, c.Body<ProfileInput>(), c.Ct);
            return profile is null ? ValidationProblem(error) : new BridgeResponse(201, "Created", Serialize(profile));
        }).WithBody<ProfileInput>(),
        new Route("GET", "profiles/{userId}", async c => Ok(await c.Get<ProfileService>().GetAsync(c.UserId, c.Ct))),
        new Route("PUT", "profiles/{userId}", async c =>
        {
            var (profile, error) = await c.Get<ProfileService>().UpdateAsync(c.UserId, c.Body<ProfileInput>(), c.Ct);
            return profile is null ? ValidationProblem(error) : Ok(profile);
        }).WithBody<ProfileInput>(),
        new Route("DELETE", "profiles/{userId}", async c =>
        {
            await c.Get<ProfileService>().DeleteAsync(c.UserId, c.Ct);
            return NoContent();
        }),
        new Route("GET", "exercises", async c => Ok(await c.Get<IExerciseStore>().AllAsync(c.Ct))),

        // ----- Plan (desktop: PlanController) -----
        new Route("GET", "profiles/{userId}/plan", async c =>
            await c.Get<PlanService>().GetActiveAsync(c.UserId, c.Ct) is { } view ? Ok(view) : NoContent()),
        new Route("POST", "profiles/{userId}/plan/generate", async c =>
        {
            var (view, error) = await c.Get<PlanService>().GenerateAsync(c.UserId, "Generated from profile", c.Ct);
            return view is not null ? Ok(view) : Problem(422, "No plan could be produced", error);
        }),
        new Route("GET", "profiles/{userId}/plan/history", async c =>
            Ok((await c.Get<PlanService>().HistoryAsync(c.UserId, c.Ct))
                .Select(p => new { p.Id, p.Version, p.IsActive, p.CreatedAtUtc, p.SplitName, p.Origin }))),
        new Route("GET", "profiles/{userId}/plan/adjustments", async c => Ok(await c.Get<PlanService>().AdjustmentsAsync(c.UserId, c.Ct))),
        new Route("POST", "profiles/{userId}/plan/adjustments", async c =>
        {
            var input = c.Body<AdjustmentInput>();
            return Ok(await c.Get<PlanService>().AdjustAsync(c.UserId, new AdjustmentRequest
            {
                Type = input.Type,
                DaysPerWeek = input.DaysPerWeek,
                ExerciseId = input.ExerciseId,
                Equipment = input.Equipment,
                Muscle = input.Muscle,
                UserNote = input.UserNote?.Trim(),
            }, c.Ct));
        }).WithBody<AdjustmentInput>(),

        // ----- Workouts (desktop: WorkoutsController) -----
        new Route("GET", "profiles/{userId}/workouts/next", async c =>
            await c.Get<WorkoutService>().NextAsync(c.UserId, c.QueryInt("day"), c.Ct) is { } view ? Ok(view) : NoContent()),
        new Route("POST", "profiles/{userId}/workouts", async c =>
        {
            var input = c.Body<WorkoutInput>();
            return Ok(await c.Get<WorkoutService>().LogAsync(c.UserId, new WorkoutLog
            {
                DayIndex = input.DayIndex,
                PerformedAtUtc = input.PerformedAtUtc?.ToUniversalTime() ?? DateTime.UtcNow,
                Notes = input.Notes,
                Exercises = input.Exercises.Select(e => new ExerciseLog
                {
                    ExerciseId = e.ExerciseId,
                    Sets = e.Sets.Select(s => new SetLog { WeightKg = s.WeightKg, Reps = s.Reps, Rir = s.Rir }).ToList(),
                }).ToList(),
            }, c.Ct));
        }).WithBody<WorkoutInput>(),
        new Route("GET", "profiles/{userId}/workouts/draft", async c =>
            await c.Get<WorkoutService>().DraftAsync(c.UserId, c.Ct) is { } draft ? Ok(draft) : NoContent()),
        new Route("PUT", "profiles/{userId}/workouts/draft", async c =>
        {
            await c.Get<WorkoutService>().SaveDraftAsync(c.UserId, c.Body<WorkoutDraft>(), c.Ct);
            return NoContent();
        }).WithBody<WorkoutDraft>(),
        new Route("DELETE", "profiles/{userId}/workouts/draft", async c =>
        {
            await c.Get<WorkoutService>().DeleteDraftAsync(c.UserId, c.Ct);
            return NoContent();
        }),
        new Route("GET", "profiles/{userId}/workouts", async c =>
            Ok(await c.Get<WorkoutService>().HistoryAsync(c.UserId, Math.Clamp(c.QueryInt("limit") ?? 20, 1, 200), c.Ct))),
        new Route("GET", "profiles/{userId}/workouts/progress", async c =>
            Ok(await c.Get<WorkoutService>().ProgressAsync(c.UserId, Math.Clamp(c.QueryInt("weeks") ?? 12, 1, 104), c.Ct))),

        // ----- Guidance (desktop: GuidanceController) -----
        new Route("GET", "profiles/{userId}/guidance", async c => Ok(await c.Get<GuidanceService>().GetAsync(c.UserId, c.Ct))),
        new Route("POST", "profiles/{userId}/guidance/bodyweight", async c =>
        {
            var input = c.Body<BodyweightInput>();
            var guidance = c.Get<GuidanceService>();
            await guidance.LogWeightAsync(c.UserId, input.DateUtc == default ? DateTime.UtcNow : input.DateUtc, input.WeightKg, c.Ct);
            return Ok(await guidance.GetAsync(c.UserId, c.Ct));
        }).WithBody<BodyweightInput>(),

        // ----- Evidence (desktop: EvidenceController) -----
        new Route("GET", "profiles/{userId}/evidence/sources", async c => Ok(await c.Get<EvidenceService>().SourcesAsync(c.UserId, c.Ct))),
        new Route("GET", "profiles/{userId}/evidence/claims", async c => Ok(await c.Get<EvidenceService>().ClaimsAsync(c.UserId, c.Ct))),
        new Route("GET", "profiles/{userId}/evidence/rules", async c => Ok(await c.Get<EvidenceService>().RulesAsync(c.UserId, c.Ct))),
        new Route("POST", "profiles/{userId}/evidence/rules", async c =>
        {
            var (rule, error) = await c.Get<EvidenceService>().AddRuleAsync(c.UserId, c.Body<RuleInput>(), c.Ct);
            return rule is null ? ValidationProblem(error) : Ok(rule);
        }).WithBody<RuleInput>(),
        new Route("DELETE", "profiles/{userId}/evidence/rules/{ruleId}", async c =>
            await c.Get<EvidenceService>().DeleteRuleAsync(c.UserId, c.Value("ruleId"), c.Ct) ? NoContent() : Problem(404, "Not Found")),
    ];

    /// <summary>
    /// Answers one request from the screens. Never throws: every failure becomes a problem response.
    /// <paramref name="path"/> is what client.ts passes, such as "/profiles/abc/workouts/next?day=2".
    /// </summary>
    public async Task<BridgeResponse> HandleAsync(string method, string path, string? body, CancellationToken ct = default)
    {
        try
        {
            var (segments, query) = Split(path);
            var verb = method.ToUpperInvariant();
            Route? match = null;
            Dictionary<string, string>? values = null;
            var pathMatched = false;
            foreach (var route in _routes)
            {
                if (route.TryMatch(segments) is not { } v) continue;
                pathMatched = true;
                if (route.Method != verb) continue;
                (match, values) = (route, v);
                break;
            }
            if (match is null || values is null)
                return pathMatched ? Problem(405, "Method Not Allowed") : Problem(404, "Not Found");

            using var scope = _services.CreateScope();
            var call = new Call(scope.ServiceProvider, values, query, body, ct);

            // The body is checked first (400), then the profile (404): the order ASP.NET Core uses for the desktop app.
            match.CheckBody?.Invoke(call);

            // The one ownership check, as ProfileOwnershipFilter does it for the desktop app.
            if (values.TryGetValue("userId", out var profileId))
            {
                var profile = await call.Get<IProfileStore>().GetAsync(profileId, ct);
                if (profile is null || profile.OwnerId != LocalOwner.Id) return Problem(404, "Profile not found");
            }

            return await match.Handler(call);
        }
        catch (BadRequestException ex)
        {
            return ex.Errors is null
                ? Problem(400, "Invalid request", ex.Message)
                : new BridgeResponse(400, "Bad Request", Serialize(new
                {
                    title = "One or more validation errors occurred.",
                    status = 400,
                    errors = ex.Errors,
                }));
        }
        catch (Exception ex)
        {
            // The same mapping as the desktop app's ApiExceptionHandler.
            var (status, title, detail) = ex switch
            {
                UserFacingException u => (u.StatusCode, "Request could not be completed", u.Message),
                NewerDataFileException n => (409, "Data file from a newer version", n.Message),
                KeyNotFoundException k => (404, "Not found", k.Message),
                ArgumentException a => (400, "Invalid request", a.Message),
                _ => (500, "Unexpected error", "Something went wrong. The error has been logged."),
            };
            if (status >= 500) _log.LogError(ex, "Unhandled exception in {Method} {Path}", method, path);
            return Problem(status, title, detail);
        }
    }

    // ----- Responses -----

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json);

    private static BridgeResponse Ok<T>(T? value) =>
        value is null ? Problem(404, "Not Found") : new BridgeResponse(200, "OK", Serialize(value));

    private static BridgeResponse NoContent() => new(204, "No Content", "");

    private static BridgeResponse ValidationProblem(string? detail) =>
        Problem(400, "One or more validation errors occurred.", detail);

    private static BridgeResponse Problem(int status, string title, string? detail = null) =>
        new(status, StatusText(status), Serialize(new { title, status, detail }));

    private static string StatusText(int status) => status switch
    {
        200 => "OK",
        201 => "Created",
        204 => "No Content",
        400 => "Bad Request",
        404 => "Not Found",
        405 => "Method Not Allowed",
        409 => "Conflict",
        422 => "Unprocessable Entity",
        _ => status >= 500 ? "Internal Server Error" : "",
    };

    // ----- Paths -----

    private static (string[] Segments, Dictionary<string, string> Query) Split(string path)
    {
        var q = path.IndexOf('?');
        var pathPart = q < 0 ? path : path[..q];
        var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (q >= 0)
        {
            foreach (var pair in path[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = pair.IndexOf('=');
                var key = Uri.UnescapeDataString(eq < 0 ? pair : pair[..eq]);
                query[key] = eq < 0 ? "" : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
            }
        }
        var segments = pathPart.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.UnescapeDataString).ToArray();
        return (segments, query);
    }

    private static HashSet<string> LicenseNames(string indexJson)
    {
        var names = new HashSet<string>(StringComparer.Ordinal) { "Apache-2.0.txt", "NOTICE.txt" };
        var root = JsonNode.Parse(indexJson);
        foreach (var c in root?["components"]?.AsArray() ?? [])
            foreach (var f in c?["files"]?.AsArray() ?? [])
                if (f?.GetValue<string>() is { } n) names.Add(n);
        return names;
    }

    private static JsonSerializerOptions CreateJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    // ----- Plumbing -----

    private sealed class OpenLinkRequest
    {
        public string Url { get; set; } = "";
    }

    private sealed class BadRequestException(string message, Dictionary<string, string[]>? errors = null) : Exception(message)
    {
        public Dictionary<string, string[]>? Errors { get; } = errors;
    }

    private sealed record Route(string Method, string Template, Func<Call, Task<BridgeResponse>> Handler)
    {
        private readonly string[] _parts = Template.Split('/');

        /// <summary>Parses and validates the body before the profile check; the handler then reuses it.</summary>
        public Action<Call>? CheckBody { get; private init; }

        public Route WithBody<T>() where T : class => this with { CheckBody = c => c.Body<T>() };

        public Dictionary<string, string>? TryMatch(string[] segments)
        {
            if (segments.Length != _parts.Length) return null;
            var values = new Dictionary<string, string>();
            for (var i = 0; i < _parts.Length; i++)
            {
                if (_parts[i].StartsWith('{')) values[_parts[i].Trim('{', '}')] = segments[i];
                else if (!string.Equals(_parts[i], segments[i], StringComparison.OrdinalIgnoreCase)) return null;
            }
            return values;
        }
    }

    /// <summary>One request: its services, route values, query and body.</summary>
    private sealed class Call(IServiceProvider services, Dictionary<string, string> values, Dictionary<string, string> query, string? body, CancellationToken ct)
    {
        public CancellationToken Ct { get; } = ct;
        public string UserId => values["userId"];
        public string Value(string name) => values[name];
        public T Get<T>() where T : notnull => services.GetRequiredService<T>();

        public int? QueryInt(string name)
        {
            if (!query.TryGetValue(name, out var raw)) return null;
            return int.TryParse(raw, out var n) ? n : throw new BadRequestException($"'{name}' must be a whole number.");
        }

        private object? _parsed;

        /// <summary>The JSON body as <typeparamref name="T"/>, validated from its attributes (400 when invalid).</summary>
        public T Body<T>() where T : class
        {
            if (_parsed is T done) return done;
            T? value;
            try
            {
                value = string.IsNullOrWhiteSpace(body) ? null : JsonSerializer.Deserialize<T>(body, Json);
            }
            catch (JsonException ex)
            {
                throw new BadRequestException("The request body is not valid.", new() { [ex.Path ?? "$"] = ["The value is not valid."] });
            }
            if (value is null) throw new BadRequestException("A request body is required.");
            var errors = InputValidator.Validate(value);
            if (errors.Count > 0) throw new BadRequestException("Validation failed.", errors);
            _parsed = value;
            return value;
        }
    }
}
