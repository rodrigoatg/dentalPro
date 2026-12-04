using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using DentalPro.Api.ClinicalRecords;
using DentalPro.Application.AccessControl;
using DentalPro.Application.Appointments;
using DentalPro.Application.ClinicalRecords;
using DentalPro.Application.Identity;
using DentalPro.Domain.Patients;
using DentalPro.Domain.Treatments;
using DentalPro.Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace DentalPro.IntegrationTests;

[Collection("Patient API")]
public sealed class ClinicalRecordOdontogramApiTests
{
    private static readonly DateTimeOffset Now = new(2044, 3, 10, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GetClinicalRecord_IncludesActiveAndResolvedOdontogramConditions()
    {
        await using var factory = new ClinicalRecordApiFactory();
        var actorId = Guid.NewGuid();
        var patientId = factory.Repository.SeedRecord(actorId,
            [new(DentalConditionCode.Caries, 16), new(DentalConditionCode.Restoration, 17)],
            resolvedConditionIndex: 0);
        using var client = factory.CreateAuthenticatedClient(actorId, PermissionCatalog.ClinicalRecordsView);

        var response = await client.GetAsync(RecordPath(patientId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var conditions = body.GetProperty("odontogram").GetProperty("conditions").EnumerateArray().ToArray();
        Assert.Equal(2, conditions.Length);
        Assert.Contains(conditions, item => item.GetProperty("status").GetString() == "Active");
        var resolved = Assert.Single(conditions, item => item.GetProperty("status").GetString() == "Resolved");
        Assert.NotEqual(Guid.Empty, resolved.GetProperty("originClinicalEntryId").GetGuid());
        Assert.NotEqual(Guid.Empty, resolved.GetProperty("resolvedClinicalEntryId").GetGuid());
        Assert.True(resolved.GetProperty("resolvedAt").ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public async Task GetClinicalRecord_WhenNoOdontogram_ReturnsNullWithoutCreatingOne()
    {
        await using var factory = new ClinicalRecordApiFactory();
        var actorId = Guid.NewGuid();
        var patientId = factory.Repository.SeedRecordWithoutOdontogram();
        using var client = factory.CreateAuthenticatedClient(actorId, PermissionCatalog.ClinicalRecordsView);

        var response = await client.GetAsync(RecordPath(patientId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, body.GetProperty("odontogram").ValueKind);
        Assert.Null(factory.Repository.LastMedicalRecord);
    }

    [Fact]
    public async Task GetHistory_OrdersEventsByTimestampThenDescendingIdAndIncludesProfessional()
    {
        await using var factory = new ClinicalRecordApiFactory();
        var actorId = Guid.NewGuid();
        var patientId = factory.Repository.SeedRecord(actorId,
            [new(DentalConditionCode.Caries, 16), new(DentalConditionCode.Fracture, 17)],
            resolvedConditionIndex: 0, reverseHistory: true);
        using var client = factory.CreateAuthenticatedClient(actorId, PermissionCatalog.ClinicalRecordsView);

        var response = await client.GetAsync(RecordPath(patientId) + "/odontogram/history");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = await response.Content.ReadFromJsonAsync<JsonElement[]>();
        Assert.NotNull(events);
        var ordered = events.OrderByDescending(item => item.GetProperty("changedAt").GetDateTimeOffset())
            .ThenByDescending(item => item.GetProperty("id").GetGuid()).ToArray();
        Assert.Equal(ordered.Select(item => item.GetProperty("id").GetGuid()),
            events.Select(item => item.GetProperty("id").GetGuid()));
        Assert.Equal(actorId, events[0].GetProperty("changedByUserId").GetGuid());
        Assert.Equal("Dentist", events[0].GetProperty("changedByFirstName").GetString());
        Assert.NotEqual(Guid.Empty, events[0].GetProperty("clinicalEntryId").GetGuid());
    }

    [Fact]
    public async Task GetHistory_WhenNoOdontogramReturnsEmptyAndRequiresViewPermissionAndPatientScope()
    {
        await using var factory = new ClinicalRecordApiFactory();
        var patientId = factory.Repository.SeedRecordWithoutOdontogram();
        var path = RecordPath(patientId) + "/odontogram/history";
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);

        var actorId = Guid.NewGuid();
        using var noPermission = factory.CreateAuthenticatedClient(actorId, PermissionCatalog.PatientsView);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPermission.GetAsync(path)).StatusCode);

        factory.Repository.PatientInScope = false;
        using var outOfScope = factory.CreateAuthenticatedClient(actorId, PermissionCatalog.ClinicalRecordsView);
        Assert.Equal(HttpStatusCode.Forbidden, (await outOfScope.GetAsync(path)).StatusCode);

        factory.Repository.PatientInScope = true;
        using var inScope = factory.CreateAuthenticatedClient(actorId, PermissionCatalog.ClinicalRecordsView);
        var response = await inScope.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await response.Content.ReadFromJsonAsync<JsonElement[]>() ?? []);
    }

    [Fact]
    public async Task PostEntry_WithoutNewFieldsPreservesExistingBehavior()
    {
        await using var factory = new ClinicalRecordApiFactory();
        var actorId = Guid.NewGuid();
        var patientId = factory.Repository.SeedRecord(actorId, []);
        using var client = factory.CreateAuthenticatedClient(actorId, PermissionCatalog.ClinicalEntriesCreate);

        var response = await client.PostAsJsonAsync(RecordPath(patientId) + "/entries", EntryBody());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(factory.Repository.LastEntry);
        Assert.Equal(0, factory.Repository.OdontogramSaveCalls);
    }

    [Fact]
    public async Task PostEntry_MapsGeneralAndLocalizedConditionsAndUsesJwtActor()
    {
        await using var factory = new ClinicalRecordApiFactory();
        var actorId = Guid.NewGuid();
        var suppliedActorId = Guid.NewGuid();
        var suppliedOdontogramId = Guid.NewGuid();
        var patientId = factory.Repository.SeedRecord(actorId, []);
        using var client = factory.CreateAuthenticatedClient(actorId, PermissionCatalog.ClinicalEntriesCreate);
        var body = EntryBody() with
        {
            NewDentalConditions =
            [
                new(16, "Caries"),
                new(17, "Fracture", "Mesial"),
                new(17, "Fracture", "Distal")
            ],
            ActorId = suppliedActorId,
            OdontogramId = suppliedOdontogramId
        };

        var response = await client.PostAsJsonAsync(RecordPath(patientId) + "/entries", body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var entryId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var conditions = factory.Repository.LastMedicalRecord!.Odontogram.Conditions;
        Assert.Equal(3, conditions.Count);
        Assert.All(conditions, condition =>
        {
            Assert.Equal(entryId, condition.OriginClinicalEntryId);
            Assert.Equal(actorId, condition.StatusHistory[0].ChangedByUserId);
        });
        Assert.NotEqual(suppliedActorId, conditions[0].StatusHistory[0].ChangedByUserId);
        Assert.NotEqual(suppliedOdontogramId, factory.Repository.LastMedicalRecord.Odontogram.Id);
        Assert.Equal(1, factory.Repository.OdontogramSaveCalls);
    }

    [Fact]
    public async Task PostEntry_ResolvesExistingConditionAndAssociatesTerminalEvent()
    {
        await using var factory = new ClinicalRecordApiFactory();
        var actorId = Guid.NewGuid();
        var patientId = factory.Repository.SeedRecord(actorId, [new(DentalConditionCode.Caries, 16)]);
        var conditionId = Assert.Single(factory.Repository.LastMedicalRecord!.Odontogram.Conditions).Id;
        using var client = factory.CreateAuthenticatedClient(actorId, PermissionCatalog.ClinicalEntriesCreate);

        var response = await client.PostAsJsonAsync(RecordPath(patientId) + "/entries", EntryBody() with
        {
            ResolveDentalConditionIds = [conditionId]
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var entryId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var resolved = Assert.Single(factory.Repository.LastMedicalRecord!.Odontogram.Conditions);
        Assert.Equal(DentalConditionStatus.Resolved, resolved.Status);
        Assert.Equal(entryId, resolved.ResolvedClinicalEntryId);
        Assert.Equal(entryId, resolved.StatusHistory[^1].ClinicalEntryId);
        Assert.Equal(1, factory.Repository.OdontogramSaveCalls);
    }

    [Theory]
    [InlineData("not-a-condition", "Mesial")]
    [InlineData("Caries", "Oclusal")]
    public async Task PostEntry_InvalidCodeOrAnatomicalSurfaceReturnsBadRequest(string code, string surface)
    {
        await using var factory = new ClinicalRecordApiFactory();
        var actorId = Guid.NewGuid();
        var patientId = factory.Repository.SeedRecord(actorId, []);
        using var client = factory.CreateAuthenticatedClient(actorId, PermissionCatalog.ClinicalEntriesCreate);

        var response = await client.PostAsJsonAsync(RecordPath(patientId) + "/entries", EntryBody() with
        {
            NewDentalConditions = [new(11, code, surface)]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Repository.LastEntry);
    }

    [Fact]
    public async Task PostEntry_AlreadyResolvedConditionAndDomainConflictsReturnConflictWithoutPartialEntry()
    {
        await using var factory = new ClinicalRecordApiFactory();
        var actorId = Guid.NewGuid();
        var patientId = factory.Repository.SeedRecord(actorId, [new(DentalConditionCode.Caries, 16)],
            resolvedConditionIndex: 0);
        var resolvedId = Assert.Single(factory.Repository.LastMedicalRecord!.Odontogram.Conditions).Id;
        using var client = factory.CreateAuthenticatedClient(actorId, PermissionCatalog.ClinicalEntriesCreate);

        var missingCondition = await client.PostAsJsonAsync(RecordPath(patientId) + "/entries", EntryBody() with
        {
            ResolveDentalConditionIds = [Guid.NewGuid()]
        });
        Assert.Equal(HttpStatusCode.NotFound, missingCondition.StatusCode);
        Assert.Null(factory.Repository.LastEntry);

        var alreadyResolved = await client.PostAsJsonAsync(RecordPath(patientId) + "/entries", EntryBody() with
        {
            ResolveDentalConditionIds = [resolvedId]
        });
        Assert.Equal(HttpStatusCode.Conflict, alreadyResolved.StatusCode);
        Assert.Null(factory.Repository.LastEntry);

        var resetPatientId = factory.Repository.SeedRecord(actorId, [new(DentalConditionCode.Crown, 16)]);
        var domainConflict = await client.PostAsJsonAsync(RecordPath(resetPatientId) + "/entries", EntryBody() with
        {
            NewDentalConditions = [new(16, "Caries", "Mesial")]
        });
        Assert.Equal(HttpStatusCode.Conflict, domainConflict.StatusCode);
        Assert.Null(factory.Repository.LastEntry);
        Assert.Equal(0, factory.Repository.OdontogramSaveCalls);
    }

    private static string RecordPath(Guid patientId) => $"/api/patients/{patientId}/medical-record";

    private static ClinicalEntryRequestBody EntryBody() => new("Consultation", Now, "API test");

    private sealed record ClinicalEntryRequestBody(string Type, DateTimeOffset OccurredAt, string Notes,
        IReadOnlyList<CreateClinicalDentalConditionRequest>? NewDentalConditions = null,
        IReadOnlyList<Guid>? ResolveDentalConditionIds = null, Guid? ActorId = null, Guid? OdontogramId = null);

    private sealed class ClinicalRecordApiFactory : WebApplicationFactory<Program>
    {
        private const string TestSigningKey = "dentalpro-clinical-record-api-test-signing-key-123456789";
        private readonly string? _previousConnectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DentalPro");
        private readonly string? _previousJwtSigningKey = Environment.GetEnvironmentVariable("Jwt__SigningKey");
        private readonly MutablePermissions _permissions = new();

        public FakeClinicalRecordRepository Repository { get; } = new();

        public ClinicalRecordApiFactory()
        {
            Environment.SetEnvironmentVariable("ConnectionStrings__DentalPro", "Host=localhost;Database=unused");
            Environment.SetEnvironmentVariable("Jwt__SigningKey", TestSigningKey);
        }

        public HttpClient CreateAuthenticatedClient(Guid actorId, params string[] permissions)
        {
            _permissions.Grant(actorId, permissions);
            var claims = new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, actorId.ToString()),
                new Claim(JwtRegisteredClaimNames.UniqueName, "clinical-record-test"),
                new Claim(JwtTokenGenerator.SecurityStampFingerprintClaim,
                    JwtTokenGenerator.CreateSecurityStampFingerprint(Guid.NewGuid().ToString("N")))
            };
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSigningKey));
            var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            var now = DateTime.UtcNow;
            var jwt = new JwtSecurityToken("DentalPro", "DentalPro.Api", claims, now, now.AddMinutes(15), credentials);
            var client = CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer", new JwtSecurityTokenHandler().WriteToken(jwt));
            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:DentalPro"] = "Host=localhost;Database=unused" }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEffectivePermissionQuery>();
                services.AddSingleton<IEffectivePermissionQuery>(_permissions);
                services.RemoveAll<IUserSessionValidator>();
                services.AddSingleton<IUserSessionValidator, ActiveSessionValidator>();
                services.RemoveAll<IClinicalRecordRepository>();
                services.AddSingleton<IClinicalRecordRepository>(Repository);
                services.RemoveAll<IClinicalUnitOfWork>();
                services.AddSingleton<IClinicalUnitOfWork, ImmediateClinicalUnitOfWork>();
                services.RemoveAll<IClinicalAuditWriter>();
                services.AddSingleton<IClinicalAuditWriter, FakeClinicalAuditWriter>();
                services.RemoveAll<IAppointmentParticipantQuery>();
                services.AddSingleton<IAppointmentParticipantQuery, ActiveClinicalParticipants>();
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                Environment.SetEnvironmentVariable("ConnectionStrings__DentalPro", _previousConnectionString);
                Environment.SetEnvironmentVariable("Jwt__SigningKey", _previousJwtSigningKey);
            }
        }
    }

    private sealed class MutablePermissions : IEffectivePermissionQuery
    {
        private readonly Dictionary<Guid, HashSet<string>> _grants = [];
        public void Grant(Guid userId, IEnumerable<string> permissions) =>
            _grants[userId] = permissions.ToHashSet(StringComparer.Ordinal);
        public Task<IReadOnlySet<string>> GetForUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlySet<string>>(_grants.TryGetValue(userId, out var grants)
                ? grants : new HashSet<string>(StringComparer.Ordinal));
        public Task<bool> HasPermissionAsync(Guid userId, string permissionCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(_grants.TryGetValue(userId, out var grants) && grants.Contains(permissionCode));
    }

    private sealed class ActiveSessionValidator : IUserSessionValidator
    {
        public Task<bool> IsCurrentAsync(Guid userId, string securityStampFingerprint,
            CancellationToken cancellationToken = default) => Task.FromResult(userId != Guid.Empty);
    }

    private sealed class ActiveClinicalParticipants : IAppointmentParticipantQuery
    {
        public Task<AppointmentPatientStatus> GetPatientStatusAsync(Guid patientId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AppointmentPatientStatus.Active);
        public Task<AppointmentDentistStatus> GetDentistStatusAsync(Guid dentistId, CancellationToken cancellationToken = default) =>
            Task.FromResult(AppointmentDentistStatus.ActiveDentist);
        public Task<IReadOnlyDictionary<Guid, AppointmentParticipantName>> GetPatientNamesAsync(
            IReadOnlyCollection<Guid> patientIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, AppointmentParticipantName>>(new Dictionary<Guid, AppointmentParticipantName>());
        public Task<IReadOnlyDictionary<Guid, AppointmentParticipantName>> GetDentistNamesAsync(
            IReadOnlyCollection<Guid> dentistIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, AppointmentParticipantName>>(new Dictionary<Guid, AppointmentParticipantName>());
        public Task<IReadOnlyList<AppointmentDentistOption>> ListActiveDentistsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AppointmentDentistOption>>([]);
    }

    private sealed class ImmediateClinicalUnitOfWork : IClinicalUnitOfWork
    {
        public Task<TResult> ExecuteAsync<TResult>(Func<CancellationToken, Task<TResult>> operation,
            CancellationToken cancellationToken = default) => operation(cancellationToken);
    }

    private sealed class FakeClinicalAuditWriter : IClinicalAuditWriter
    {
        public Task AddAsync(ClinicalAuditEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeClinicalRecordRepository : IClinicalRecordRepository
    {
        private readonly Dictionary<Guid, MedicalRecord> _medicalRecords = [];
        private readonly Dictionary<Guid, ClinicalRecordDetails> _details = [];
        public bool PatientInScope { get; set; } = true;
        public MedicalRecord? LastMedicalRecord { get; private set; }
        public ClinicalEntry? LastEntry { get; private set; }
        public int OdontogramSaveCalls { get; private set; }

        public Guid SeedRecord(Guid actorId, IReadOnlyList<ClinicalDentalConditionCommand> conditions,
            int? resolvedConditionIndex = null, bool reverseHistory = false)
        {
            var patientId = Guid.NewGuid();
            var recordId = Guid.NewGuid();
            var odontogram = Odontogram.Rehydrate(Guid.NewGuid(), recordId, Now, Now);
            foreach (var registration in conditions)
            {
                var sourceId = Guid.NewGuid();
                odontogram.RecordClinicalChanges([new DentalConditionRegistration(registration.Code,
                    ToothNumber.Create(registration.ToothNumber), registration.Surface, registration.Notes)],
                    [], sourceId, actorId, Now);
            }
            if (resolvedConditionIndex is { } index)
            {
                var conditionId = odontogram.Conditions[index].Id;
                odontogram.RecordClinicalChanges([], [conditionId], Guid.NewGuid(), actorId, Now.AddDays(1));
            }
            var record = MedicalRecord.Rehydrate(recordId, patientId, 101, Now, null, Now, Now, odontogram);
            _medicalRecords[patientId] = record;
            LastMedicalRecord = record;
            var conditionDetails = odontogram.Conditions.Select(condition => new ClinicalDentalConditionDetails(
                condition.Id, condition.ToothNumber.Value, condition.Code, condition.Surface, condition.Notes,
                condition.Status, condition.CreatedAt, condition.OriginClinicalEntryId,
                condition.ResolvedAt, condition.ResolvedClinicalEntryId)).ToArray();
            var history = odontogram.Conditions.SelectMany(condition => condition.StatusHistory.Select(item =>
                new ClinicalDentalConditionHistoryDetails(item.Id, item.DentalConditionId,
                    condition.ToothNumber.Value, condition.Code, condition.Surface, item.PreviousStatus,
                    item.NewStatus, item.ChangedAt, item.ClinicalEntryId, item.ChangedByUserId,
                    "Dentist", "Test"))).ToArray();
            if (reverseHistory) Array.Reverse(history);
            _details[patientId] = Details(patientId, new ClinicalOdontogramDetails(odontogram.Id,
                conditionDetails, history));
            return patientId;
        }

        public Guid SeedRecordWithoutOdontogram()
        {
            var patientId = Guid.NewGuid();
            _details[patientId] = Details(patientId, null);
            return patientId;
        }

        public Task<MedicalRecord?> GetForUpdateAsync(Guid patientId, CancellationToken cancellationToken = default)
        {
            _medicalRecords.TryGetValue(patientId, out var record);
            LastMedicalRecord = record;
            return Task.FromResult(record);
        }
        public Task<ClinicalRecordDetails?> GetAsync(Guid patientId, CancellationToken cancellationToken = default)
        {
            _details.TryGetValue(patientId, out var details);
            return Task.FromResult(details);
        }
        public Task<bool> HasPatientScopeAsync(Guid patientId, Guid dentistId, CancellationToken cancellationToken = default) =>
            Task.FromResult(PatientInScope);
        public Task<bool> AppointmentIsConfirmedForAsync(Guid appointmentId, Guid patientId, Guid dentistId,
            CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task UpdateMedicalRecordAsync(MedicalRecord medicalRecord, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
        public Task AddEntryAsync(ClinicalEntry entry, ClinicalEntryVersion initialVersion,
            IReadOnlyList<Treatment> treatments, CancellationToken cancellationToken = default)
        {
            LastEntry = entry;
            return Task.CompletedTask;
        }
        public Task SaveOdontogramAsync(Odontogram odontogram, CancellationToken cancellationToken = default)
        {
            OdontogramSaveCalls++;
            return Task.CompletedTask;
        }

        private static ClinicalRecordDetails Details(Guid patientId, ClinicalOdontogramDetails? odontogram) =>
            new(Guid.NewGuid(), patientId, "Patient", "Test", 101, Now, null, [], odontogram);
    }
}
