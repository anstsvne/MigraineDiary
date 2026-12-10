using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MigraineDiary.Api.Contracts.Auth;
using MigraineDiary.Api.Tests.Infrastructure;
using Xunit;

namespace MigraineDiary.Api.Tests;

[Collection("API integration tests")]
public sealed class MedicationEffectivenessApiTests
{
    private readonly HttpClient _client;
    private const string Attacks = "/api/migraine-attacks";

    public MedicationEffectivenessApiTests(ApiTestFixture fixture)
    {
        _client = fixture.Client;
    }

    [Theory]
    [InlineData(null, "NotAssessed")]
    [InlineData("NotAssessed", "NotAssessed")]
    [InlineData("Helped", "Helped")]
    [InlineData("PartiallyHelped", "PartiallyHelped")]
    [InlineData("DidNotHelp", "DidNotHelp")]
    public async Task Create_ShouldPersistEffectiveness(string? input, string expected)
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var attack = await CreateAttackAsync(token, Intake(medication, input));
        var intake = Assert.Single(Intakes(attack));
        Assert.Equal(expected, Effectiveness(intake));
        var stored = Assert.Single(Intakes(await GetAttackAsync(token, Id(attack))));
        Assert.Equal(Id(intake), Id(stored));
        Assert.Equal(expected, Effectiveness(stored));
        using var response = await SendAsync(HttpMethod.Get, Attacks + "?page=1&pageSize=20", token);
        var list = await ReadAsync(response, HttpStatusCode.OK);
        var item = Assert.Single(list.GetProperty("items").EnumerateArray());
        Assert.Equal(Id(attack), Id(item));
        Assert.Equal(expected, Effectiveness(Assert.Single(Intakes(item))));
    }

    [Fact]
    public async Task Update_ShouldChangeAndResetEffectivenessWithoutChangingId()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var attack = await CreateAttackAsync(token, Intake(medication, "Helped"));
        var id = Id(Assert.Single(Intakes(attack)));
        var updated = await UpdateAttackAsync(token, Id(attack), Intake(medication, "DidNotHelp", id));
        AssertIntake(Assert.Single(Intakes(updated)), id, "DidNotHelp");
        var reset = await UpdateAttackAsync(token, Id(attack), Intake(medication, "NotAssessed", id));
        AssertIntake(Assert.Single(Intakes(reset)), id, "NotAssessed");
        AssertIntake(Assert.Single(Intakes(await GetAttackAsync(token, Id(attack)))), id, "NotAssessed");
    }

    [Fact]
    public async Task Update_WithIdAndWithoutEffectiveness_ShouldPreserveRatingWhenDosageChanges()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var attack = await CreateAttackAsync(token, Intake(medication, "Helped"));
        var id = Id(Assert.Single(Intakes(attack)));
        await UpdateAttackAsync(token, Id(attack), Intake(medication, id: id, dosage: "200 mg"));
        var stored = Assert.Single(Intakes(await GetAttackAsync(token, Id(attack))));
        AssertIntake(stored, id, "Helped");
        Assert.Equal("200 mg", stored.GetProperty("dosage").GetString());
    }

    [Fact]
    public async Task Update_LegacyUnchangedIntake_ShouldPreserveRatingAndId()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var attack = await CreateAttackAsync(token, Intake(medication, "PartiallyHelped"));
        var id = Id(Assert.Single(Intakes(attack)));
        await UpdateAttackAsync(token, Id(attack), Intake(medication));
        AssertIntake(Assert.Single(Intakes(await GetAttackAsync(token, Id(attack)))), id, "PartiallyHelped");
    }

    [Fact]
    public async Task RepeatedMedication_ShouldKeepIndependentRatingsAfterReordering()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var attack = await CreateAttackAsync(token, Intake(medication, "Helped"), Intake(medication, "DidNotHelp"));
        var entries = Intakes(attack);
        Assert.Equal(2, entries.Length);
        var firstId = Id(Assert.Single(entries, x => Effectiveness(x) == "Helped"));
        var secondId = Id(Assert.Single(entries, x => Effectiveness(x) == "DidNotHelp"));
        Assert.NotEqual(firstId, secondId);
        await UpdateAttackAsync(token, Id(attack), Intake(medication, id: secondId), Intake(medication, "PartiallyHelped", firstId));
        var stored = Intakes(await GetAttackAsync(token, Id(attack)));
        Assert.Equal(2, stored.Length);
        AssertIntake(Assert.Single(stored, x => Id(x) == firstId), firstId, "PartiallyHelped");
        AssertIntake(Assert.Single(stored, x => Id(x) == secondId), secondId, "DidNotHelp");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task InvalidEffectiveness_ShouldReturnBadRequest(bool update, bool numeric)
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var body = Intake(medication);
        body["effectiveness"] = numeric ? (object)999 : "UnknownRating";
        if (!update)
        {
            using var response = await SendAsync(HttpMethod.Post, Attacks, token, AttackBody(body));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return;
        }
        var attack = await CreateAttackAsync(token, Intake(medication, "Helped"));
        var id = Id(Assert.Single(Intakes(attack)));
        body["id"] = id;
        using var rejected = await SendAsync(HttpMethod.Put, $"{Attacks}/{Id(attack)}", token, AttackBody(body));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        AssertIntake(Assert.Single(Intakes(await GetAttackAsync(token, Id(attack)))), id, "Helped");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_WithIntakeFromAnotherAttack_ShouldReject(bool differentUser)
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var attack = await CreateAttackAsync(token, Intake(medication, "Helped"));
        var ownerToken = differentUser ? await LoginNewUserAsync() : token;
        var otherMedication = differentUser ? await CreateMedicationAsync(ownerToken) : medication;
        var otherAttack = await CreateAttackAsync(ownerToken, Intake(otherMedication, "DidNotHelp"));
        var foreignId = Id(Assert.Single(Intakes(otherAttack)));
        using var response = await SendAsync(HttpMethod.Put, $"{Attacks}/{Id(attack)}", token,
            AttackBody(Intake(medication, "NotAssessed", foreignId)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertIntake(Assert.Single(Intakes(await GetAttackAsync(token, Id(attack)))), Id(Assert.Single(Intakes(attack))), "Helped");
        AssertIntake(Assert.Single(Intakes(await GetAttackAsync(ownerToken, Id(otherAttack)))), foreignId, "DidNotHelp");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Attack_WithAnotherUsersMedication_ShouldReject(bool update)
    {
        var token = await LoginNewUserAsync();
        var otherToken = await LoginNewUserAsync();
        var foreignMedication = await CreateMedicationAsync(otherToken);
        var otherAttack = await CreateAttackAsync(otherToken, Intake(foreignMedication, "DidNotHelp"));
        if (!update)
        {
            using var response = await SendAsync(HttpMethod.Post, Attacks, token,
                AttackBody(Intake(foreignMedication, "Helped")));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var listResponse = await SendAsync(HttpMethod.Get, Attacks + "?page=1&pageSize=20", token);
            var list = await ReadAsync(listResponse, HttpStatusCode.OK);
            Assert.Empty(list.GetProperty("items").EnumerateArray());
        }
        else
        {
            var medication = await CreateMedicationAsync(token);
            var attack = await CreateAttackAsync(token, Intake(medication, "Helped"));
            var originalId = Id(Assert.Single(Intakes(attack)));
            using var response = await SendAsync(HttpMethod.Put, $"{Attacks}/{Id(attack)}", token,
                AttackBody(Intake(foreignMedication, "DidNotHelp")));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var stored = Assert.Single(Intakes(await GetAttackAsync(token, Id(attack))));
            AssertIntake(stored, originalId, "Helped");
            Assert.Equal(medication, stored.GetProperty("medicationId").GetGuid());
        }
        var otherStored = Assert.Single(Intakes(await GetAttackAsync(otherToken, Id(otherAttack))));
        AssertIntake(otherStored, Id(Assert.Single(Intakes(otherAttack))), "DidNotHelp");
        Assert.Equal(foreignMedication, otherStored.GetProperty("medicationId").GetGuid());
    }

    [Fact]
    public async Task Update_WithDuplicateIntakeId_ShouldReject()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var attack = await CreateAttackAsync(token, Intake(medication, "Helped"));
        var id = Id(Assert.Single(Intakes(attack)));
        using var response = await SendAsync(HttpMethod.Put, $"{Attacks}/{Id(attack)}", token,
            AttackBody(Intake(medication, "DidNotHelp", id), Intake(medication, "Helped", id)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertIntake(Assert.Single(Intakes(await GetAttackAsync(token, Id(attack)))), id, "Helped");
    }

    [Fact]
    public async Task Create_WithExistingIntakeId_ShouldReject()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var attack = await CreateAttackAsync(token, Intake(medication, "Helped"));
        var id = Id(Assert.Single(Intakes(attack)));
        using var response = await SendAsync(HttpMethod.Post, Attacks, token, AttackBody(Intake(medication, "DidNotHelp", id)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertIntake(Assert.Single(Intakes(await GetAttackAsync(token, Id(attack)))), id, "Helped");
    }

    [Fact]
    public async Task Update_ShouldAddNewAndRemoveOmittedIntakes()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var attack = await CreateAttackAsync(token, Intake(medication, "Helped"), Intake(medication, "DidNotHelp", dosage: "100 mg"));
        var entries = Intakes(attack);
        var keep = Id(Assert.Single(entries, x => Effectiveness(x) == "Helped"));
        var remove = Id(Assert.Single(entries, x => Effectiveness(x) == "DidNotHelp"));
        await UpdateAttackAsync(token, Id(attack), Intake(medication, id: keep), Intake(medication, dosage: "300 mg"));
        var stored = Intakes(await GetAttackAsync(token, Id(attack)));
        Assert.Equal(2, stored.Length);
        AssertIntake(Assert.Single(stored, x => Id(x) == keep), keep, "Helped");
        Assert.DoesNotContain(stored, x => Id(x) == remove);
        var added = Assert.Single(stored, x => Id(x) != keep);
        Assert.Equal("NotAssessed", Effectiveness(added));
        Assert.Equal("300 mg", added.GetProperty("dosage").GetString());
    }

    [Fact]
    public async Task Update_AmbiguousLegacyIntakes_ShouldRejectWithoutLosingRatings()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var attack = await CreateAttackAsync(token, Intake(medication, "Helped"), Intake(medication, "DidNotHelp"));
        using var response = await SendAsync(HttpMethod.Put, $"{Attacks}/{Id(attack)}", token, AttackBody(Intake(medication)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var stored = Intakes(await GetAttackAsync(token, Id(attack)));
        Assert.Equal(2, stored.Length);
        foreach (var previous in Intakes(attack))
            AssertIntake(Assert.Single(stored, x => Id(x) == Id(previous)), Id(previous), Effectiveness(previous));
    }

    [Fact]
    public async Task Update_WithIdAndDifferentMedication_ShouldReject()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var replacement = await CreateMedicationAsync(token);
        var attack = await CreateAttackAsync(token, Intake(medication, "Helped"));
        var id = Id(Assert.Single(Intakes(attack)));
        using var response = await SendAsync(HttpMethod.Put, $"{Attacks}/{Id(attack)}", token, AttackBody(Intake(replacement, "DidNotHelp", id)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var stored = Assert.Single(Intakes(await GetAttackAsync(token, Id(attack))));
        AssertIntake(stored, id, "Helped");
        Assert.Equal(medication, stored.GetProperty("medicationId").GetGuid());
    }

    [Fact]
    public async Task Statistics_ShouldGroupMedicationEffectivenessByMedicationAndRating()
    {
        var token = await LoginNewUserAsync();

        var medicationA = await CreateMedicationAsync(token);
        var medicationB = await CreateMedicationAsync(token);

        await CreateAttackAsync(
            token,
            Intake(medicationA, "Helped"),
            Intake(medicationB, "NotAssessed"));

        await CreateAttackAsync(
            token,
            Intake(medicationA, "PartiallyHelped"),
            Intake(medicationB, "DidNotHelp"));

        using var response = await SendAsync(
            HttpMethod.Get,
            $"{Attacks}/statistics",
            token);

        var statistics = await ReadAsync(response, HttpStatusCode.OK);

        var rows = statistics
            .GetProperty("medicationEffectiveness")
            .EnumerateArray()
            .ToArray();

        Assert.Equal(4, rows.Length);

        AssertEffectivenessCount(rows, medicationA, "Helped", 1);
        AssertEffectivenessCount(rows, medicationA, "PartiallyHelped", 1);
        AssertEffectivenessCount(rows, medicationB, "NotAssessed", 1);
        AssertEffectivenessCount(rows, medicationB, "DidNotHelp", 1);
    }

    [Fact]
    public async Task Statistics_ShouldCalculateMaximumDuration()
    {
        var token = await LoginNewUserAsync();

        await CreateTimedAttackAsync(
            token,
            new DateTimeOffset(2026, 11, 12, 8, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero));

        await CreateTimedAttackAsync(
            token,
            new DateTimeOffset(2026, 11, 13, 7, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 13, 11, 0, 0, TimeSpan.Zero));

        // Приступ без точного времени.
        await CreateAttackAsync(token);

        using var response = await SendAsync(
            HttpMethod.Get,
            $"{Attacks}/statistics",
            token);

        var statistics = await ReadAsync(response, HttpStatusCode.OK);

        Assert.Equal(3, statistics.GetProperty("attackCount").GetInt32());

        Assert.Equal(
            180,
            statistics.GetProperty("averageDurationMinutes").GetDouble());

        Assert.Equal(
            240,
            statistics.GetProperty("maxDurationMinutes").GetDouble());

        Assert.Equal(
            2,
            statistics.GetProperty("knownDurationAttackCount").GetInt32());

        Assert.Equal(
            1,
            statistics.GetProperty("unknownDurationAttackCount").GetInt32());
    }

    [Fact]
    public async Task Statistics_ShouldFilterMedicationEffectivenessByPeriod()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);

        await CreateAttackForDateAsync(
            token,
            new DateOnly(2026, 11, 12),
            Intake(medication, "Helped"));

        await CreateAttackForDateAsync(
            token,
            new DateOnly(2026, 11, 13),
            Intake(medication, "DidNotHelp"));

        using var response = await SendAsync(
            HttpMethod.Get,
            $"{Attacks}/statistics?fromDate=2026-11-12&toDate=2026-11-12",
            token);

        var statistics = await ReadAsync(response, HttpStatusCode.OK);

        Assert.Equal(1, statistics.GetProperty("attackCount").GetInt32());

        var rows = statistics
            .GetProperty("medicationEffectiveness")
            .EnumerateArray()
            .ToArray();

        Assert.Single(rows);

        AssertEffectivenessCount(rows, medication, "Helped", 1);
    }

    [Fact]
    public async Task Statistics_ShouldNotIncludeAnotherUsersMedicationData()
    {
        var firstToken = await LoginNewUserAsync();
        var secondToken = await LoginNewUserAsync();

        var firstMedication = await CreateMedicationAsync(firstToken);
        var secondMedication = await CreateMedicationAsync(secondToken);

        await CreateAttackAsync(
            firstToken,
            Intake(firstMedication, "Helped"));

        await CreateAttackAsync(
            secondToken,
            Intake(secondMedication, "DidNotHelp"));

        using var response = await SendAsync(
            HttpMethod.Get,
            $"{Attacks}/statistics",
            firstToken);

        var statistics = await ReadAsync(response, HttpStatusCode.OK);

        Assert.Equal(1, statistics.GetProperty("attackCount").GetInt32());

        var rows = statistics
            .GetProperty("medicationEffectiveness")
            .EnumerateArray()
            .ToArray();

        Assert.Single(rows);

        Assert.Equal(
            firstMedication,
            rows[0].GetProperty("medicationId").GetGuid());

        Assert.DoesNotContain(
            rows,
            x => x.GetProperty("medicationId").GetGuid() == secondMedication);
    }

    [Fact]
    public async Task Statistics_WithoutAttacks_ShouldReturnEmptyMedicationEffectiveness()
    {
        var token = await LoginNewUserAsync();

        using var response = await SendAsync(
            HttpMethod.Get,
            $"{Attacks}/statistics",
            token);

        var statistics = await ReadAsync(response, HttpStatusCode.OK);

        Assert.Equal(0, statistics.GetProperty("attackCount").GetInt32());

        Assert.Equal(JsonValueKind.Null, statistics.GetProperty("maxDurationMinutes").ValueKind);

        Assert.Empty(
            statistics.GetProperty("medicationEffectiveness")
                .EnumerateArray());
    }

    [Fact]
    public async Task Statistics_ShouldCalculateDurationAcrossDifferentDates()
    {
        var token = await LoginNewUserAsync();

        await CreateTimedAttackAsync(
            token,
            new DateTimeOffset(2026, 11, 12, 22, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 13, 2, 0, 0, TimeSpan.Zero));

        using var response = await SendAsync(
            HttpMethod.Get,
            $"{Attacks}/statistics",
            token);

        var statistics = await ReadAsync(
            response,
            HttpStatusCode.OK);

        Assert.Equal(
            240,
            statistics.GetProperty("averageDurationMinutes").GetDouble());

        Assert.Equal(
            240,
            statistics.GetProperty("maxDurationMinutes").GetDouble());

        Assert.Equal(
            1,
            statistics.GetProperty("knownDurationAttackCount").GetInt32());

        Assert.Equal(
            0,
            statistics.GetProperty("unknownDurationAttackCount").GetInt32());
    }

    [Fact]
    public async Task SingleDayIntake_WithoutDate_ShouldInferAttackDate()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var intake = Intake(medication, "Helped");
        intake.Remove("takenDate");
        intake["takenAt"] = null;

        var attack = await CreateAttackAsync(token, intake);
        var saved = Assert.Single(Intakes(attack));
        Assert.Equal("2026-11-12", saved.GetProperty("takenDate").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("takenAt").ValueKind);
    }

    [Fact]
    public async Task MultiDayIntake_WithoutDate_ShouldReturnBadRequest()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var intake = Intake(medication, "Helped");
        intake.Remove("takenDate");
        intake["takenAt"] = null;
        using var response = await SendAsync(HttpMethod.Post, Attacks, token, new
        {
            startDate = "2026-11-30", endDate = "2026-12-01",
            intensity = 5, painLocation = "LeftSide", medications = new[] { intake }
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task IntakeDate_OutsideAttack_ShouldReturnBadRequest()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var intake = Intake(medication, "Helped");
        intake["takenDate"] = "2026-11-13";
        intake["takenAt"] = null;
        using var response = await SendAsync(HttpMethod.Post, Attacks, token, AttackBody(intake));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task IntakeDate_ConflictingWithExactTime_ShouldReturnBadRequest()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var intake = Intake(medication, "Helped");
        intake["takenDate"] = "2026-11-12";
        intake["takenAt"] = "2026-11-13T00:30:00Z";

        using var response = await SendAsync(
            HttpMethod.Post, Attacks, token, AttackBody(intake));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task IntakeDate_WithTimeAndOriginalTimezone_ShouldPreserveCalendarDay()
    {
        var token = await LoginNewUserAsync();
        var medication = await CreateMedicationAsync(token);
        var intake = Intake(medication, "Helped");
        intake["takenAt"] = "2026-11-12T00:30:00+07:00";

        var attack = await CreateAttackAsync(token, intake);
        var saved = Assert.Single(Intakes(attack));
        Assert.Equal("2026-11-12", saved.GetProperty("takenDate").GetString());
        Assert.Equal(DateTimeOffset.Parse("2026-11-11T17:30:00Z"),
            saved.GetProperty("takenAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task MultiDayAttack_SeveralIntakes_AreCountedInTheirOwnMonths()
    {
        var token = await LoginNewUserAsync();
        var medicationA = await CreateMedicationAsync(token);
        var medicationB = await CreateMedicationAsync(token);
        var nov = Intake(medicationA, "Helped");
        nov["takenDate"] = "2026-11-30";
        nov["takenAt"] = null;
        var decSameMedication = Intake(medicationA, "DidNotHelp");
        decSameMedication["takenDate"] = "2026-12-01";
        decSameMedication["takenAt"] = null;
        var decRepeatedMedication = Intake(medicationA, "DidNotHelp");
        decRepeatedMedication["takenDate"] = "2026-12-01";
        decRepeatedMedication["takenAt"] = null;
        var decOtherMedication = Intake(medicationB, "PartiallyHelped");
        decOtherMedication["takenDate"] = "2026-12-01";
        decOtherMedication["takenAt"] = null;

        var attack = await CreateAttackWithBodyAsync(token, new
        {
            startDate = "2026-11-30", endDate = "2026-12-01",
            intensity = 5, painLocation = "LeftSide",
            medications = new[] { nov, decSameMedication, decRepeatedMedication, decOtherMedication }
        });
        var intakes = Intakes(attack);
        Assert.Equal(4, intakes.Length);
        Assert.Equal(4, intakes.Select(Id).Distinct().Count());
        Assert.All(intakes, x => Assert.Equal(JsonValueKind.Null, x.GetProperty("takenAt").ValueKind));

        using var novResponse = await SendAsync(HttpMethod.Get,
            $"{Attacks}/statistics?fromDate=2026-11-01&toDate=2026-11-30", token);
        var novStats = await ReadAsync(novResponse, HttpStatusCode.OK);
        var novRows = novStats.GetProperty("medicationEffectiveness").EnumerateArray().ToArray();
        Assert.Single(novRows);
        AssertEffectivenessCount(novRows, medicationA, "Helped", 1);

        using var decResponse = await SendAsync(HttpMethod.Get,
            $"{Attacks}/statistics?fromDate=2026-12-01&toDate=2026-12-31", token);
        var decStats = await ReadAsync(decResponse, HttpStatusCode.OK);
        var decRows = decStats.GetProperty("medicationEffectiveness").EnumerateArray().ToArray();
        Assert.Equal(2, decRows.Length);
        AssertEffectivenessCount(decRows, medicationA, "DidNotHelp", 2);
        AssertEffectivenessCount(decRows, medicationB, "PartiallyHelped", 1);
    }


    [Fact]
    public async Task DeleteAttack_ShouldCascadeDeleteItsMedicationIntakesOnly()
    {
        var token = await LoginNewUserAsync();
        var medicationId = await CreateMedicationAsync(token);

        // Создаём два приступа с одним и тем же препаратом.
        var firstAttack = await CreateAttackForDateAsync(
            token,
            new DateOnly(2026, 11, 12),
            Intake(medicationId, "Helped"));

        var secondAttack = await CreateAttackForDateAsync(
            token,
            new DateOnly(2026, 11, 13),
            Intake(medicationId, "DidNotHelp"));

        var firstAttackId = Id(firstAttack);
        var secondAttackId = Id(secondAttack);

        var firstIntakeId = Id(Assert.Single(Intakes(firstAttack)));
        var secondIntakeId = Id(Assert.Single(Intakes(secondAttack)));

        Assert.NotEqual(firstIntakeId, secondIntakeId);

        // Удаляем первый приступ.
        using var deleteAttackResponse = await SendAsync(
            HttpMethod.Delete,
            $"{Attacks}/{firstAttackId}",
            token);

        Assert.Equal(
            HttpStatusCode.NoContent,
            deleteAttackResponse.StatusCode);

        // Проверяем, что приступ действительно удалён.
        using var deletedAttackResponse = await SendAsync(
            HttpMethod.Get,
            $"{Attacks}/{firstAttackId}",
            token);

        Assert.Equal(
            HttpStatusCode.NotFound,
            deletedAttackResponse.StatusCode);

        // Проверяем, что второй приступ и его приём сохранились.
        var remainingAttack = await GetAttackAsync(token, secondAttackId);
        var remainingIntake = Assert.Single(Intakes(remainingAttack));

        Assert.Equal(secondIntakeId, Id(remainingIntake));
        Assert.Equal("DidNotHelp", Effectiveness(remainingIntake));

        // Проверяем, что препарат остался в справочнике.
        using var medicationResponse = await SendAsync(
            HttpMethod.Get,
            $"/api/medications/{medicationId}",
            token);

        Assert.Equal(
            HttpStatusCode.OK,
            medicationResponse.StatusCode);

        // Удаляем второй приступ.
        using var secondDeleteResponse = await SendAsync(
            HttpMethod.Delete,
            $"{Attacks}/{secondAttackId}",
            token);

        Assert.Equal(
            HttpStatusCode.NoContent,
            secondDeleteResponse.StatusCode);

        // Теперь препарат больше не используется.
        // Его можно удалить из справочника.
        using var deleteMedicationResponse = await SendAsync(
            HttpMethod.Delete,
            $"/api/medications/{medicationId}",
            token);

        Assert.Equal(
            HttpStatusCode.NoContent,
            deleteMedicationResponse.StatusCode);

        // Проверяем окончательное удаление препарата.
        using var deletedMedicationResponse = await SendAsync(
            HttpMethod.Get,
            $"/api/medications/{medicationId}",
            token);

        Assert.Equal(
            HttpStatusCode.NotFound,
            deletedMedicationResponse.StatusCode);
    }


    private static void AssertEffectivenessCount(
        JsonElement[] rows,
        Guid medicationId,
        string effectiveness,
        int expectedCount)
    {
        var item = Assert.Single(
            rows, x =>
                x.GetProperty("medicationId").GetGuid() == medicationId &&
                x.GetProperty("effectiveness").GetString() == effectiveness);

        Assert.Equal(
            expectedCount,
            item.GetProperty("count").GetInt32());
    }

    private async Task<JsonElement> CreateAttackForDateAsync(
        string token,
        DateOnly date,
        params object[] intakes)
    {
        // Align the test intake dates with this deliberately chosen attack date.
        foreach (var intake in intakes.OfType<Dictionary<string, object?>>())
        {
            intake["takenDate"] = date.ToString("yyyy-MM-dd");
            intake["takenAt"] = null;
        }

        var body = new
        {
            startDate = date.ToString("yyyy-MM-dd"),
            endDate = date.ToString("yyyy-MM-dd"),
            intensity = 5,
            painLocation = "LeftSide",
            medications = intakes
        };

        return await CreateAttackWithBodyAsync(token, body);
    }

    private async Task<JsonElement> CreateTimedAttackAsync(
        string token,
        DateTimeOffset startAt,
        DateTimeOffset endAt)
    {
        var body = new
        {
            startDate = DateOnly.FromDateTime(startAt.UtcDateTime)
                .ToString("yyyy-MM-dd"),

            endDate = DateOnly.FromDateTime(endAt.UtcDateTime)
                .ToString("yyyy-MM-dd"),

            startAt,
            endAt,
            intensity = 5,
            painLocation = "LeftSide",
            medications = Array.Empty<object>()
        };

        return await CreateAttackWithBodyAsync(token, body);
    }

    private async Task<JsonElement> CreateAttackWithBodyAsync(
        string token,
        object body)
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            Attacks,
            token,
            body);

        return await ReadAsync(response, HttpStatusCode.Created);
    }
    private static Dictionary<string, object?> Intake(Guid medication, string? rating = null, Guid? id = null, string dosage = "400 mg")
    {
        var result = new Dictionary<string, object?>
        {
            ["medicationId"] = medication,
            ["dosage"] = dosage,
            ["takenDate"] = "2026-11-12",
            ["takenAt"] = "2026-11-12T10:00:00Z"
        };
        if (rating is not null) result["effectiveness"] = rating;
        if (id.HasValue) result["id"] = id.Value;
        return result;
    }

    private static object AttackBody(params object[] intakes) => new
    {
        startDate = "2026-11-12", endDate = "2026-11-12", intensity = 5,
        painLocation = "LeftSide", medications = intakes
    };

    private async Task<Guid> CreateMedicationAsync(string token)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/medications", token, new { name = $"Test medication {Guid.NewGuid():N}" });
        return Id(await ReadAsync(response, HttpStatusCode.Created));
    }

    private async Task<JsonElement> CreateAttackAsync(string token, params object[] intakes)
    {
        using var response = await SendAsync(HttpMethod.Post, Attacks, token, AttackBody(intakes));
        return await ReadAsync(response, HttpStatusCode.Created);
    }

    private async Task<JsonElement> UpdateAttackAsync(string token, Guid id, params object[] intakes)
    {
        using var response = await SendAsync(HttpMethod.Put, $"{Attacks}/{id}", token, AttackBody(intakes));
        return await ReadAsync(response, HttpStatusCode.OK);
    }

    private async Task<JsonElement> GetAttackAsync(string token, Guid id)
    {
        using var response = await SendAsync(HttpMethod.Get, $"{Attacks}/{id}", token);
        return await ReadAsync(response, HttpStatusCode.OK);
    }

    private static JsonElement[] Intakes(JsonElement attack) => attack.GetProperty("medications").EnumerateArray().ToArray();
    private static string Effectiveness(JsonElement intake) => intake.GetProperty("effectiveness").GetString()!;
    private static void AssertIntake(JsonElement intake, Guid id, string expected)
    {
        Assert.Equal(id, Id(intake));
        Assert.Equal(expected, Effectiveness(intake));
    }

    private async Task<string> LoginNewUserAsync()
    {
        var email = $"med-effect-{Guid.NewGuid():N}@example.com";
        const string password = "Password123";
        using var registered = await _client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Name = "Medication Effectiveness Test User",
            Email = email,
            Password = password,
            ConfirmPassword = password
        });
        Assert.Equal(HttpStatusCode.OK, registered.StatusCode);
        using var loggedIn = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = email,
            Password = password
        });
        var login = await ReadAsync(loggedIn, HttpStatusCode.OK);
        return login.GetProperty("accessToken").GetString()!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string uri, string token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await _client.SendAsync(request);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {response.StatusCode}: {content}");
        using var document = JsonDocument.Parse(content);
        return document.RootElement.Clone();
    }

    private static Guid Id(JsonElement item) => item.GetProperty("id").GetGuid();

}
