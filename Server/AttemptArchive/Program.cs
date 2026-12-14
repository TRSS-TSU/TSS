using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 2 * 1024 * 1024);
var origins = (builder.Configuration["ArchiveOrigins"] ?? "https://moodle.foundry.prod.texnet1.net,http://localhost:8766,http://127.0.0.1:8766").Split(',');
var passwordHash = builder.Configuration["ViewerPasswordHash"] ?? throw new InvalidOperationException("ViewerPasswordHash is required.");
var dbPath = builder.Configuration["ArchiveDatabase"] ?? "/var/lib/tss2-attempts/attempts.db";
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dbPath))!);
var connectionString = new SqliteConnectionStringBuilder { DataSource = dbPath, DefaultTimeout = 10 }.ToString();
builder.Services.Configure<ForwardedHeadersOptions>(o => { o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto; });
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).WithMethods("POST").WithHeaders("Content-Type")));
builder.Services.AddRateLimiter(o => {
    o.RejectionStatusCode = 429;
    // Classroom users can share one public IP; allow a full class to submit together.
    o.AddPolicy("submit", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new() { PermitLimit = 240, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c =>
        c.Request.Path == "/api/attempts" ? RateLimitPartition.GetFixedWindowLimiter("uploads", _ => new() { PermitLimit = 3000, Window = TimeSpan.FromHours(1), QueueLimit = 0 }) : RateLimitPartition.GetNoLimiter("other"));
    o.AddPolicy("viewer", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new() { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
using (var db = Open()) {
    using var cmd = db.CreateCommand();
    cmd.CommandText = """
        PRAGMA journal_mode=WAL;
        CREATE TABLE IF NOT EXISTS attempts (
          id INTEGER PRIMARY KEY, attempt_id TEXT NOT NULL, learner_id TEXT NOT NULL,
          learner_name TEXT NOT NULL, environment TEXT NOT NULL, scenario TEXT NOT NULL,
          received_at TEXT NOT NULL, lms_submitted INTEGER NOT NULL,
          report_hash TEXT NOT NULL, payload TEXT NOT NULL,
          UNIQUE(environment, learner_id, attempt_id));
        CREATE INDEX IF NOT EXISTS attempts_received ON attempts(id DESC);
        """;
    cmd.ExecuteNonQuery();
}
var app = builder.Build();
app.UseForwardedHeaders();
app.UseRouting();
app.UseCors();
app.UseRateLimiter();
app.Use(async (context, next) => {
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    if (context.Request.Path.StartsWithSegments("/viewer")) {
        var valid = false;
        try {
            var header = context.Request.Headers.Authorization.ToString();
            if (header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)) {
                var pair = Encoding.UTF8.GetString(Convert.FromBase64String(header[6..])).Split(':', 2);
                valid = pair.Length == 2 && pair[0] == "michael" && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(pair[1])), Convert.FromHexString(passwordHash));
            }
        } catch (FormatException) { }
        if (!valid) { context.Response.StatusCode = 401; context.Response.Headers.WWWAuthenticate = "Basic realm=\"TSS2 Attempt Archive\", charset=\"UTF-8\""; return; }
    }
    await next();
});
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapPost("/api/attempts", async (HttpContext context) => {
    if (!origins.Contains(context.Request.Headers.Origin.ToString(), StringComparer.Ordinal)) return Results.StatusCode(403);
    if (!context.Request.HasJsonContentType()) return Results.StatusCode(415);
    JsonDocument document;
    try { document = await JsonDocument.ParseAsync(context.Request.Body, new() { MaxDepth = 32 }); }
    catch (JsonException) { return Results.BadRequest(new { error = "Invalid JSON." }); }
    using (document) {
        var body = document.RootElement;
        if (!Validate(body, out var error)) return Results.BadRequest(new { error });
        var report = body.GetProperty("report");
        var id = report.GetProperty("attemptId").GetString()!;
        var learner = body.GetProperty("learnerId").GetString()!;
        var environment = body.GetProperty("environment").GetString()!;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(report.GetRawText())));
        var lms = body.GetProperty("lmsSubmitted").GetBoolean();
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var query = db.CreateCommand(); query.Transaction = tx;
        query.CommandText = "SELECT id, report_hash FROM attempts WHERE environment=$env AND learner_id=$learner AND attempt_id=$attempt";
        query.Parameters.AddWithValue("$env", environment); query.Parameters.AddWithValue("$learner", learner); query.Parameters.AddWithValue("$attempt", id);
        long? existing = null;
        using (var reader = query.ExecuteReader()) { if (reader.Read()) { existing = reader.GetInt64(0); if (reader.GetString(1) != hash) return Results.Conflict(new { error = "This attempt ID already has different results." }); } }
        using var save = db.CreateCommand(); save.Transaction = tx;
        if (existing.HasValue) {
            save.CommandText = "UPDATE attempts SET lms_submitted=MAX(lms_submitted,$lms) WHERE id=$id";
            save.Parameters.AddWithValue("$id", existing.Value);
        } else {
            save.CommandText = "INSERT INTO attempts(attempt_id,learner_id,learner_name,environment,scenario,received_at,lms_submitted,report_hash,payload) VALUES($attempt,$learner,$name,$env,$scenario,$received,$lms,$hash,$payload)";
            save.Parameters.AddWithValue("$attempt", id); save.Parameters.AddWithValue("$learner", learner);
            save.Parameters.AddWithValue("$name", body.GetProperty("learnerName").GetString()!); save.Parameters.AddWithValue("$env", environment);
            save.Parameters.AddWithValue("$scenario", report.GetProperty("scenarioId").GetString()!);
            save.Parameters.AddWithValue("$received", DateTimeOffset.UtcNow.ToString("O"));
            save.Parameters.AddWithValue("$hash", hash); save.Parameters.AddWithValue("$payload", body.GetRawText());
        }
        save.Parameters.AddWithValue("$lms", lms ? 1 : 0); save.ExecuteNonQuery(); tx.Commit();
        return Results.Ok(new { saved = true, attemptId = id, duplicate = existing.HasValue });
    }
}).RequireRateLimiting("submit");
app.MapGet("/viewer/", () => Results.Content(File.ReadAllText(Path.Combine(app.Environment.ContentRootPath, "viewer.html")), "text/html")).RequireRateLimiting("viewer");
app.MapGet("/viewer/attempts", (int? before, string? environment) => {
    using var db = Open(); using var cmd = db.CreateCommand();
    cmd.CommandText = """
        WITH stages AS (
            SELECT *, NULLIF(json_extract(payload,'$.report.sessionId'),'') AS session_id,
                json_extract(payload,'$.report.submissionStage') AS stage,
                CASE WHEN json_extract(payload,'$.report.hasScore') THEN json_extract(payload,'$.report.score') END AS score,
                CASE WHEN json_extract(payload,'$.report.hasScore') THEN json_extract(payload,'$.report.passed') END AS passed,
                json_extract(payload,'$.report.progression') AS progression
            FROM attempts WHERE ($env='' OR environment=$env)
        ), sessions AS (
            SELECT environment,learner_id,COALESCE(session_id,attempt_id) AS run,
                COALESCE(MAX(CASE WHEN stage='initial' THEN id END),MIN(id)) AS first_id,
                MAX(CASE WHEN stage='final' THEN id END) AS final_id,
                MAX(id) AS sort_id
            FROM stages GROUP BY environment,learner_id,run
        )
        SELECT first.id,s.run,first.learner_id,first.learner_name,first.environment,first.scenario,first.received_at,
            first.lms_submitted,first.score,first.passed,final.id,final.score,
            COALESCE(final.progression,first.progression),s.sort_id,first.session_id
        FROM sessions s JOIN stages first ON first.id=s.first_id LEFT JOIN stages final ON final.id=s.final_id
        WHERE s.sort_id < $before ORDER BY s.sort_id DESC LIMIT 100
        """;
    cmd.Parameters.AddWithValue("$before", before ?? int.MaxValue); cmd.Parameters.AddWithValue("$env", environment ?? "");
    using var reader = cmd.ExecuteReader(); var rows = new List<object>();
    while (reader.Read()) rows.Add(new {
        id = reader.GetInt64(0), attemptId = reader.GetString(1), learnerId = reader.GetString(2),
        learnerName = reader.GetString(3), environment = reader.GetString(4), scenario = reader.GetString(5),
        receivedAt = reader.GetString(6), lmsSubmitted = reader.GetInt64(7) == 1,
        score = reader.IsDBNull(8) ? (double?)null : reader.GetDouble(8),
        passed = reader.IsDBNull(9) ? (bool?)null : reader.GetInt64(9) == 1,
        correctionId = reader.IsDBNull(10) ? (long?)null : reader.GetInt64(10),
        correctionScore = reader.IsDBNull(11) ? (double?)null : reader.GetDouble(11),
        progression = reader.IsDBNull(12) ? (bool?)null : reader.GetInt64(12) == 1,
        cursor = reader.GetInt64(13), correctionWorkflow = !reader.IsDBNull(14)
    });
    return Results.Ok(rows);
}).RequireRateLimiting("viewer");
app.MapGet("/viewer/attempts/{id:long}", (long id) => {
    using var db = Open(); using var cmd = db.CreateCommand(); cmd.CommandText = "SELECT payload,lms_submitted,received_at FROM attempts WHERE id=$id"; cmd.Parameters.AddWithValue("$id", id);
    using var reader = cmd.ExecuteReader();
    return reader.Read() ? Results.Ok(new { payload = JsonSerializer.Deserialize<JsonElement>(reader.GetString(0)), lmsSubmitted = reader.GetInt64(1) == 1, receivedAt = reader.GetString(2), verification = "Client-reported; not independently verified by Moodle." }) : Results.NotFound();
}).RequireRateLimiting("viewer");
app.Run();

SqliteConnection Open() { var db = new SqliteConnection(connectionString); db.Open(); return db; }
static bool Validate(JsonElement body, out string error) {
    error = "Invalid attempt report.";
    try {
        if (body.ValueKind != JsonValueKind.Object || body.GetProperty("schemaVersion").GetInt32() != 1) return false;
        foreach (var name in new[] { "learnerId", "learnerName", "environment", "submittedAt" }) if (body.GetProperty(name).ValueKind != JsonValueKind.String || body.GetProperty(name).GetString()!.Length > 256) return false;
        if (string.IsNullOrWhiteSpace(body.GetProperty("learnerId").GetString()) || body.GetProperty("environment").GetString() != "test") return false;
        if (!DateTimeOffset.TryParse(body.GetProperty("submittedAt").GetString(), out _)) return false;
        _ = body.GetProperty("lmsSubmitted").GetBoolean();
        var r = body.GetProperty("report");
        if (!Regex.IsMatch(r.GetProperty("attemptId").GetString() ?? "", "\\A[a-f0-9]{32}\\z")) return false;
        if (r.GetProperty("schemaVersion").GetInt32() != 2 || string.IsNullOrWhiteSpace(r.GetProperty("scenarioId").GetString()) || r.GetProperty("scenarioId").GetString()!.Length > 256) return false;
        if (r.GetProperty("applicationVersion").ValueKind != JsonValueKind.String || r.GetProperty("applicationVersion").GetString()!.Length > 128) return false;
        var staged = r.TryGetProperty("sessionId", out var sessionId) && sessionId.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(sessionId.GetString());
        if (staged && (!Regex.IsMatch(sessionId.GetString()!, "\\A[a-f0-9]{32}\\z") ||
            r.GetProperty("submissionStage").GetString() is not ("initial" or "final"))) return false;
        var objectives = r.GetProperty("objectives"); var tasks = r.GetProperty("tasks"); var items = r.GetProperty("items");
        if (objectives.GetArrayLength() != 4 || items.GetArrayLength() > 10000 || tasks.GetArrayLength() > 100) return false;
        if (r.TryGetProperty("devices", out var devices) && devices.GetArrayLength() > 100) return false;
        var objectiveIds = new HashSet<string>();
        foreach (var objective in objectives.EnumerateArray()) {
            var objectiveId = objective.GetProperty("id").GetString() ?? "";
            if (!Regex.IsMatch(objectiveId, "\\AWP[1-4]\\z") || !objectiveIds.Add(objectiveId)) return false;
            _ = objective.GetProperty("isComplete").GetBoolean();
        }
        if (!r.GetProperty("hasScore").GetBoolean()) { error = ""; return tasks.GetArrayLength() == 0; }
        var score = r.GetProperty("score").GetDouble(); var passing = r.GetProperty("passingScore").GetDouble();
        if (!double.IsFinite(score) || score < 0 || score > 100 || !double.IsFinite(passing) || passing < 0 || passing > 100 || r.GetProperty("maximumScore").GetDouble() != 100) return false;
        if (tasks.GetArrayLength() < 1) return false;
        var ids = new HashSet<string>(); double earned = 0, maximum = 0, raw = 0; var critical = new List<string>();
        foreach (var task in tasks.EnumerateArray()) {
            var id = task.GetProperty("id").GetString() ?? "";
            var points = task.GetProperty("pointsEarned").GetDouble(); var possible = task.GetProperty("pointsPossible").GetDouble();
            if (id.Length > 255 || !id.StartsWith("B4.") || !ids.Add(id) || !double.IsFinite(points) || !double.IsFinite(possible) || possible <= 0 || points < 0 || points > possible) return false;
            earned += points; maximum += possible;
            var isCritical = task.GetProperty("critical").GetBoolean();
            if (isCritical && !task.GetProperty("isComplete").GetBoolean()) critical.Add(id[3..]);
            if (staged)
            {
                var correct = task.GetProperty("correctCount").GetInt32();
                var required = task.GetProperty("requiredCount").GetInt32();
                if (required < 1 || correct < 0 || correct > required) return false;
                raw += isCritical ? points : task.GetProperty("feedbackState").GetString() == "not_attempted" ? 0 : possible * correct / required;
            }
        }
        if (Math.Abs(maximum - 100) > .001 || Math.Abs(Math.Round(earned, 2) - score) > .001 || r.GetProperty("passed").GetBoolean() != ((staged ? raw : score) >= passing && critical.Count == 0)) return false;
        if (!critical.SequenceEqual(r.GetProperty("criticalFailures").EnumerateArray().Select(x => x.GetString()))) return false;
        error = ""; return true;
    } catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException or OverflowException or ArgumentException) { return false; }
}
