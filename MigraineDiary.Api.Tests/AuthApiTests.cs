using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MigraineDiary.Api.Contracts.Auth;
using MigraineDiary.Api.Contracts.Medications;
using MigraineDiary.Api.Contracts.MigraineAttacks;
using MigraineDiary.Api.Contracts.VitalMeasurements;
using MigraineDiary.Api.Data;
using MigraineDiary.Api.Enums;
using MigraineDiary.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using MigraineDiary.Api.Entities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MigraineDiary.Api.Tests;

[Collection("API integration tests")]
public sealed class AuthApiTests
{
    private readonly ApiTestFixture _fixture;
    private readonly HttpClient _client;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            Converters =
            {
                new JsonStringEnumConverter()
            }
        };

    public AuthApiTests(
        ApiTestFixture fixture)
    {
        _fixture = fixture;
        _client = fixture.Client;
    }

    [Fact]
    public async Task Register_ShouldCreateUser()
    {
        var email = CreateEmail();

        var request = new RegisterRequest
        {
            Name = "Test User",
            Email = email,
            Password = "Password123",
            ConfirmPassword = "Password123"
        };

        var response =
            await _client.PostAsJsonAsync(
                "/api/auth/register",
                request);

        Assert.Equal(
            HttpStatusCode.OK,
            response.StatusCode);

        var result =
            await response.Content
                .ReadFromJsonAsync<RegisterResponse>();

        Assert.NotNull(result);
        Assert.Equal(email, result.Email);
        Assert.Equal("Test User", result.Name);
        Assert.NotEqual(Guid.Empty, result.Id);
    }

    [Fact]
    public async Task Register_WithExistingEmail_ShouldReturnConflict()
    {
        var email = CreateEmail();

        var request = new RegisterRequest
        {
            Name = "Test User",
            Email = email,
            Password = "Password123",
            ConfirmPassword = "Password123"
        };

        var firstResponse =
            await _client.PostAsJsonAsync(
                "/api/auth/register",
                request);

        Assert.Equal(
            HttpStatusCode.OK,
            firstResponse.StatusCode);

        var secondResponse =
            await _client.PostAsJsonAsync(
                "/api/auth/register",
                request);

        Assert.Equal(
            HttpStatusCode.Conflict,
            secondResponse.StatusCode);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ShouldReturnToken()
    {
        var email = CreateEmail();

        await RegisterAsync(
            email,
            "Password123");

        var response =
            await LoginAsync(
                email,
                "Password123");

        Assert.Equal(
            HttpStatusCode.OK,
            response.StatusCode);

        var result =
            await ReadJsonAsync<LoginResponse>(
                response);

        Assert.NotNull(result);

        Assert.False(
            string.IsNullOrWhiteSpace(
                result.AccessToken));

        Assert.Equal(
            email,
            result.Email);

        Assert.True(
            result.ExpiresAt >
            DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ShouldReturnUnauthorized()
    {
        var email = CreateEmail();

        await RegisterAsync(
            email,
            "Password123");

        var response =
            await LoginAsync(
                email,
                "WrongPassword123");

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            response.StatusCode);
    }

    [Fact]
    public async Task Me_WithoutToken_ShouldReturnUnauthorized()
    {
        var response =
            await _client.GetAsync(
                "/api/auth/me");

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            response.StatusCode);
    }

    [Fact]
    public async Task Me_WithValidToken_ShouldReturnCurrentUser()
    {
        var session =
            await CreateUserAndLoginAsync();

        var response =
            await SendAuthorizedAsync(
                HttpMethod.Get,
                "/api/auth/me",
                session.Token);

        Assert.Equal(
            HttpStatusCode.OK,
            response.StatusCode);

        var user =
            await ReadJsonAsync<MeResponse>(
                response);

        Assert.NotNull(user);

        Assert.Equal(
            session.Email,
            user.Email);

        Assert.Equal(
            "Test User",
            user.Name);
    }

    [Fact]
    public async Task UpdateMe_ShouldUpdateNameAndEmail()
    {
        var session =
            await CreateUserAndLoginAsync();

        var newEmail =
            CreateEmail();

        var response =
            await SendAuthorizedAsync(
                HttpMethod.Put,
                "/api/auth/me",
                session.Token,
                new UpdateProfileRequest
                {
                    Name = "Updated User",
                    Email = newEmail
                });

        Assert.Equal(
            HttpStatusCode.OK,
            response.StatusCode);

        var updated =
            await ReadJsonAsync<MeResponse>(
                response);

        Assert.NotNull(updated);

        Assert.Equal(
            session.UserId,
            updated.Id);

        Assert.Equal(
            "Updated User",
            updated.Name);

        Assert.Equal(
            newEmail,
            updated.Email);

        var meResponse =
            await SendAuthorizedAsync(
                HttpMethod.Get,
                "/api/auth/me",
                session.Token);

        Assert.Equal(
            HttpStatusCode.OK,
            meResponse.StatusCode);

        var currentUser =
            await ReadJsonAsync<MeResponse>(
                meResponse);

        Assert.NotNull(currentUser);

        Assert.Equal(
            "Updated User",
            currentUser.Name);

        Assert.Equal(
            newEmail,
            currentUser.Email);

        var oldEmailLogin =
            await LoginAsync(
                session.Email,
                session.Password);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            oldEmailLogin.StatusCode);

        var newEmailLogin =
            await LoginAsync(
                newEmail,
                session.Password);

        Assert.Equal(
            HttpStatusCode.OK,
            newEmailLogin.StatusCode);
    }

    [Fact]
    public async Task UpdateMe_WithExistingEmail_ShouldReturnConflict()
    {
        var firstUser =
            await CreateUserAndLoginAsync();

        var secondUser =
            await CreateUserAndLoginAsync();

        var response =
            await SendAuthorizedAsync(
                HttpMethod.Put,
                "/api/auth/me",
                secondUser.Token,
                new UpdateProfileRequest
                {
                    Name = "Second User",
                    Email = firstUser.Email
                });

        Assert.Equal(
            HttpStatusCode.Conflict,
            response.StatusCode);
    }

    [Fact]
    public async Task UpdateMe_WithInvalidEmail_ShouldReturnBadRequest()
    {
        var session =
            await CreateUserAndLoginAsync();

        var response =
            await SendAuthorizedAsync(
                HttpMethod.Put,
                "/api/auth/me",
                session.Token,
                new UpdateProfileRequest
                {
                    Name = "Updated User",
                    Email = "not-an-email"
                });

        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_ShouldReplacePassword()
    {
        var session =
            await CreateUserAndLoginAsync();

        const string newPassword =
            "NewPassword456";

        var response =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/auth/change-password",
                session.Token,
                new ChangePasswordRequest
                {
                    CurrentPassword =
                        session.Password,

                    NewPassword =
                        newPassword,

                    ConfirmNewPassword =
                        newPassword
                });

        Assert.Equal(
            HttpStatusCode.NoContent,
            response.StatusCode);

        var oldPasswordLogin =
            await LoginAsync(
                session.Email,
                session.Password);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            oldPasswordLogin.StatusCode);

        var newPasswordLogin =
            await LoginAsync(
                session.Email,
                newPassword);

        Assert.Equal(
            HttpStatusCode.OK,
            newPasswordLogin.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_ShouldRevokeExistingTokens()
    {
        var session = await CreateUserAndLoginAsync();
        var other = await CreateUserAndLoginAsync();
        var secondLogin = await LoginAsync(session.Email, session.Password);
        var second = await ReadJsonAsync<LoginResponse>(secondLogin);
        Assert.NotNull(second);
        const string password = "NewPassword456";
        var changed = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/change-password", session.Token,
            new ChangePasswordRequest { CurrentPassword = session.Password, NewPassword = password, ConfirmNewPassword = password });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        foreach (var token in new[] { session.Token, second.AccessToken })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", token)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAuthorizedAsync(HttpMethod.Get, "/api/migraine-attacks", token)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", other.Token)).StatusCode);
        var login = await LoginAsync(session.Email, password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var fresh = await ReadJsonAsync<LoginResponse>(login);
        Assert.NotNull(fresh);
        Assert.Equal(HttpStatusCode.OK, (await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", fresh.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WithSamePassword_ShouldReturnBadRequest()
    {
        var session = await CreateUserAndLoginAsync();

        var response = await SendAuthorizedAsync(
            HttpMethod.Post,
            "/api/auth/change-password",
            session.Token,
            new ChangePasswordRequest
            {
                CurrentPassword = session.Password,
                NewPassword = session.Password,
                ConfirmNewPassword = session.Password
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var loginResponse = await LoginAsync(session.Email, session.Password);
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WithWrongCurrentPassword_ShouldReturnBadRequest()
    {
        var session =
            await CreateUserAndLoginAsync();

        var response =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/auth/change-password",
                session.Token,
                new ChangePasswordRequest
                {
                    CurrentPassword =
                        "WrongPassword123",

                    NewPassword =
                        "NewPassword456",

                    ConfirmNewPassword =
                        "NewPassword456"
                });

        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);

        var loginResponse =
            await LoginAsync(
                session.Email,
                session.Password);

        Assert.Equal(
            HttpStatusCode.OK,
            loginResponse.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WithMismatchedConfirmation_ShouldReturnBadRequest()
    {
        var session =
            await CreateUserAndLoginAsync();

        var response =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/auth/change-password",
                session.Token,
                new ChangePasswordRequest
                {
                    CurrentPassword =
                        session.Password,

                    NewPassword =
                        "NewPassword456",

                    ConfirmNewPassword =
                        "DifferentPassword456"
                });

        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);
    }

    [Fact]
    public async Task DeleteMe_WithWrongPassword_ShouldReturnBadRequest()
    {
        var session =
            await CreateUserAndLoginAsync();

        var response =
            await SendAuthorizedAsync(
                HttpMethod.Delete,
                "/api/auth/me",
                session.Token,
                new DeleteAccountRequest
                {
                    Password =
                        "WrongPassword123"
                });

        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);

        var loginResponse =
            await LoginAsync(
                session.Email,
                session.Password);

        Assert.Equal(
            HttpStatusCode.OK,
            loginResponse.StatusCode);
    }

    [Fact]
    public async Task DeleteMe_ShouldDeleteAccountAndRelatedData()
    {
        var session =
            await CreateUserAndLoginAsync();

        var medicationResponse =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/medications",
                session.Token,
                new CreateMedicationRequest
                {
                    Name = "Delete account medication"
                });

        Assert.Equal(
            HttpStatusCode.Created,
            medicationResponse.StatusCode);

        var medication =
            await ReadJsonAsync<MedicationResponse>(
                medicationResponse);

        Assert.NotNull(medication);

        var attackResponse =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/migraine-attacks",
                session.Token,
                new CreateMigraineAttackRequest
                {
                    StartAt =
                        new DateTimeOffset(
                            2026, 11, 21,
                            8, 0, 0,
                            TimeSpan.Zero),

                    EndAt =
                        new DateTimeOffset(
                            2026, 11, 21,
                            12, 0, 0,
                            TimeSpan.Zero),

                    Intensity = 7,

                    PainLocation =
                        PainLocation.LeftSide,

                    Notes =
                        "Account deletion test",

                    Medications =
                    [
                        new AttackMedicationRequest
                        {
                            MedicationId =
                                medication.Id,

                            Dosage =
                                "400 mg",

                            TakenAt =
                                new DateTimeOffset(
                                    2026, 11, 21,
                                    9, 0, 0,
                                    TimeSpan.Zero)
                        }
                    ]
                });

        Assert.Equal(
            HttpStatusCode.Created,
            attackResponse.StatusCode);

        var vitalResponse =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/vital-measurements",
                session.Token,
                new CreateVitalMeasurementRequest
                {
                    SystolicPressure = 120,
                    DiastolicPressure = 80,
                    Pulse = 70,

                    MeasuredAt =
                        new DateTimeOffset(
                            2026, 11, 21,
                            10, 0, 0,
                            TimeSpan.Zero),

                    Notes =
                        "Account deletion test"
                });

        Assert.Equal(
            HttpStatusCode.Created,
            vitalResponse.StatusCode);

        using (var scope =
               _fixture.Factory.Services.CreateScope())
        {
            var dbContext =
                scope.ServiceProvider
                    .GetRequiredService<AppDbContext>();

            var linkExists =
                await dbContext.AttackMedications
                    .AnyAsync(
                        x =>
                            x.MedicationId ==
                            medication.Id);

            Assert.True(linkExists);
        }

        var deleteResponse =
            await SendAuthorizedAsync(
                HttpMethod.Delete,
                "/api/auth/me",
                session.Token,
                new DeleteAccountRequest
                {
                    Password =
                        session.Password
                });

        Assert.Equal(
            HttpStatusCode.NoContent,
            deleteResponse.StatusCode);

        using (var scope =
               _fixture.Factory.Services.CreateScope())
        {
            var dbContext =
                scope.ServiceProvider
                    .GetRequiredService<AppDbContext>();

            Assert.False(
                await dbContext.Users
                    .AnyAsync(
                        x =>
                            x.Id ==
                            session.UserId));

            Assert.False(
                await dbContext.MigraineAttacks
                    .AnyAsync(
                        x =>
                            x.UserId ==
                            session.UserId));

            Assert.False(
                await dbContext.Medications
                    .AnyAsync(
                        x =>
                            x.UserId ==
                            session.UserId));

            Assert.False(
                await dbContext.VitalMeasurements
                    .AnyAsync(
                        x =>
                            x.UserId ==
                            session.UserId));

            Assert.False(
                await dbContext.AttackMedications
                    .AnyAsync(
                        x =>
                            x.MedicationId ==
                            medication.Id));
        }

        var loginResponse =
            await LoginAsync(
                session.Email,
                session.Password);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            loginResponse.StatusCode);

        var meResponse =
            await SendAuthorizedAsync(
                HttpMethod.Get,
                "/api/auth/me",
                session.Token);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            meResponse.StatusCode);
    }

    [Fact]
    public async Task DeleteMe_ShouldPreserveOtherUsersData()
    {
        var session =
            await CreateUserAndLoginAsync();

        var medicationResponse =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/medications",
                session.Token,
                new CreateMedicationRequest
                {
                    Name = "Delete account medication"
                });

        Assert.Equal(
            HttpStatusCode.Created,
            medicationResponse.StatusCode);

        var medication =
            await ReadJsonAsync<MedicationResponse>(
                medicationResponse);

        Assert.NotNull(medication);

        var attackResponse =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/migraine-attacks",
                session.Token,
                new CreateMigraineAttackRequest
                {
                    StartAt =
                        new DateTimeOffset(
                            2026, 11, 21,
                            8, 0, 0,
                            TimeSpan.Zero),

                    EndAt =
                        new DateTimeOffset(
                            2026, 11, 21,
                            12, 0, 0,
                            TimeSpan.Zero),

                    Intensity = 7,

                    PainLocation =
                        PainLocation.LeftSide,

                    Notes =
                        "Account deletion test",

                    Medications =
                    [
                        new AttackMedicationRequest
                        {
                            MedicationId =
                                medication.Id,

                            Dosage =
                                "400 mg",

                            TakenAt =
                                new DateTimeOffset(
                                    2026, 11, 21,
                                    9, 0, 0,
                                    TimeSpan.Zero)
                        }
                    ]
                });

        Assert.Equal(
            HttpStatusCode.Created,
            attackResponse.StatusCode);

        var vitalResponse =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/vital-measurements",
                session.Token,
                new CreateVitalMeasurementRequest
                {
                    SystolicPressure = 120,
                    DiastolicPressure = 80,
                    Pulse = 70,

                    MeasuredAt =
                        new DateTimeOffset(
                            2026, 11, 21,
                            10, 0, 0,
                            TimeSpan.Zero),

                    Notes =
                        "Account deletion test"
                });

        Assert.Equal(
            HttpStatusCode.Created,
            vitalResponse.StatusCode);

        var other = await CreateUserAndLoginAsync();
        var otherMedicationResponse =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/medications",
                other.Token,
                new CreateMedicationRequest
                {
                    Name = "Delete account otherMedication"
                });

        Assert.Equal(
            HttpStatusCode.Created,
            otherMedicationResponse.StatusCode);

        var otherMedication =
            await ReadJsonAsync<MedicationResponse>(
                otherMedicationResponse);

        Assert.NotNull(otherMedication);

        var otherAttackResponse =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/migraine-attacks",
                other.Token,
                new CreateMigraineAttackRequest
                {
                    StartAt =
                        new DateTimeOffset(
                            2026, 11, 21,
                            8, 0, 0,
                            TimeSpan.Zero),

                    EndAt =
                        new DateTimeOffset(
                            2026, 11, 21,
                            12, 0, 0,
                            TimeSpan.Zero),

                    Intensity = 7,

                    PainLocation =
                        PainLocation.LeftSide,

                    Notes =
                        "Account deletion test",

                    Medications =
                    [
                        new AttackMedicationRequest
                        {
                            MedicationId =
                                otherMedication.Id,

                            Dosage =
                                "400 mg",

                            TakenAt =
                                new DateTimeOffset(
                                    2026, 11, 21,
                                    9, 0, 0,
                                    TimeSpan.Zero)
                        }
                    ]
                });

        Assert.Equal(
            HttpStatusCode.Created,
            otherAttackResponse.StatusCode);

        var otherVitalResponse =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/vital-measurements",
                other.Token,
                new CreateVitalMeasurementRequest
                {
                    SystolicPressure = 120,
                    DiastolicPressure = 80,
                    Pulse = 70,

                    MeasuredAt =
                        new DateTimeOffset(
                            2026, 11, 21,
                            10, 0, 0,
                            TimeSpan.Zero),

                    Notes =
                        "Account deletion test"
                });

        Assert.Equal(
            HttpStatusCode.Created,
            otherVitalResponse.StatusCode);


        var otherAttackId = (await ReadJsonAsync<JsonElement>(otherAttackResponse)).GetProperty("id").GetGuid();
        var otherVitalId = (await ReadJsonAsync<JsonElement>(otherVitalResponse)).GetProperty("id").GetGuid();
        using (var scope =
               _fixture.Factory.Services.CreateScope())
        {
            var dbContext =
                scope.ServiceProvider
                    .GetRequiredService<AppDbContext>();

            var linkExists =
                await dbContext.AttackMedications
                    .AnyAsync(
                        x =>
                            x.MedicationId ==
                            medication.Id);

            Assert.True(linkExists);
        }

        var deleteResponse =
            await SendAuthorizedAsync(
                HttpMethod.Delete,
                "/api/auth/me",
                session.Token,
                new DeleteAccountRequest
                {
                    Password =
                        session.Password
                });

        Assert.Equal(
            HttpStatusCode.NoContent,
            deleteResponse.StatusCode);

        using (var scope =
               _fixture.Factory.Services.CreateScope())
        {
            var dbContext =
                scope.ServiceProvider
                    .GetRequiredService<AppDbContext>();

            Assert.False(
                await dbContext.Users
                    .AnyAsync(
                        x =>
                            x.Id ==
                            session.UserId));

            Assert.False(
                await dbContext.MigraineAttacks
                    .AnyAsync(
                        x =>
                            x.UserId ==
                            session.UserId));

            Assert.False(
                await dbContext.Medications
                    .AnyAsync(
                        x =>
                            x.UserId ==
                            session.UserId));

            Assert.False(
                await dbContext.VitalMeasurements
                    .AnyAsync(
                        x =>
                            x.UserId ==
                            session.UserId));

            Assert.False(
                await dbContext.AttackMedications
                    .AnyAsync(
                        x =>
                            x.MedicationId ==
                            medication.Id));

            Assert.True(await dbContext.Users.AnyAsync(x => x.Id == other.UserId));
            Assert.True(await dbContext.MigraineAttacks.AnyAsync(x => x.Id == otherAttackId && x.UserId == other.UserId));
            Assert.True(await dbContext.Medications.AnyAsync(x => x.Id == otherMedication.Id && x.UserId == other.UserId));
            Assert.True(await dbContext.VitalMeasurements.AnyAsync(x => x.Id == otherVitalId && x.UserId == other.UserId));
            Assert.True(await dbContext.AttackMedications.AnyAsync(x => x.MigraineAttackId == otherAttackId && x.MedicationId == otherMedication.Id));
        }

        using var otherMe = await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", other.Token);
        Assert.Equal(HttpStatusCode.OK, otherMe.StatusCode);

        var loginResponse =
            await LoginAsync(
                session.Email,
                session.Password);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            loginResponse.StatusCode);

        var meResponse =
            await SendAuthorizedAsync(
                HttpMethod.Get,
                "/api/auth/me",
                session.Token);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            meResponse.StatusCode);
    }

    [Fact]
    public async Task DeletedUserToken_ShouldNotAllowCreatingAttack()
    {
        var session =
            await CreateUserAndLoginAsync();

        var deleteResponse =
            await SendAuthorizedAsync(
                HttpMethod.Delete,
                "/api/auth/me",
                session.Token,
                new DeleteAccountRequest
                {
                    Password =
                        session.Password
                });

        Assert.Equal(
            HttpStatusCode.NoContent,
            deleteResponse.StatusCode);

        var attackResponse =
            await SendAuthorizedAsync(
                HttpMethod.Post,
                "/api/migraine-attacks",
                session.Token,
                new CreateMigraineAttackRequest
                {
                    StartAt =
                        new DateTimeOffset(
                            2026, 11, 23,
                            10, 0, 0,
                            TimeSpan.Zero),

                    EndAt =
                        new DateTimeOffset(
                            2026, 11, 23,
                            12, 0, 0,
                            TimeSpan.Zero),

                    Intensity = 6,

                    PainLocation =
                        PainLocation.LeftSide,

                    Notes =
                        "Deleted user stale token test"
                });

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            attackResponse.StatusCode);
    }

    [Theory]
    [InlineData("login", 10)]
    [InlineData("register", 5)]
    public async Task AuthRateLimit_ShouldRejectExcessRequests(string endpoint, int limit)
    {
        using var factory = _fixture.CreateRateLimitedFactory();
        using var client = factory.CreateClient();
        for (var i = 0; i < limit; i++)
        {
            using var response = await client.PostAsJsonAsync("/api/auth/" + endpoint, new { });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        using var rejected = await client.PostAsJsonAsync("/api/auth/" + endpoint, new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.Contains("Retry-After"));
        using var json = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
        Assert.Equal("too_many_requests", json.RootElement.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData(7, HttpStatusCode.BadRequest)]
    [InlineData(8, HttpStatusCode.OK)]
    [InlineData(128, HttpStatusCode.OK)]
    [InlineData(129, HttpStatusCode.BadRequest)]
    public async Task Register_ShouldValidatePasswordLength(int length, HttpStatusCode expected)
    {
        var password = new string('a', length);
        using var response = await _client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Name = "Test User", Email = CreateEmail(), Password = password, ConfirmPassword = password
        });
        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(7, HttpStatusCode.BadRequest)]
    [InlineData(128, HttpStatusCode.NoContent)]
    [InlineData(129, HttpStatusCode.BadRequest)]
    public async Task ChangePassword_ShouldValidateLength(int length, HttpStatusCode expected)
    {
        var session = await CreateUserAndLoginAsync();
        var password = new string('b', length);
        using var response = await SendAuthorizedAsync(HttpMethod.Post, "/api/auth/change-password", session.Token,
            new ChangePasswordRequest { CurrentPassword = session.Password, NewPassword = password, ConfirmNewPassword = password });
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithLongEmail_ShouldReturnBadRequest()
    {
        using var response = await LoginAsync(new string('a', 321) + "@example.com", "Password123");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(129)]
    public async Task Login_ShouldUpgradeLegacyHashWithoutRevokingSession(int length)
    {
        var session = await CreateUserAndLoginAsync();
        var password = new string('c', length);
        using var scope = _fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.SingleAsync(x => x.Id == session.UserId);
        var stamp = user.SecurityStamp;
        var legacy = new PasswordHasher<User>(Options.Create(new PasswordHasherOptions
        {
            CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV2
        }));
        var oldHash = legacy.HashPassword(user, password);
        user.PasswordHash = oldHash;
        await db.SaveChangesAsync();
        using var wrong = await LoginAsync(session.Email, "WrongPassword123");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        await db.Entry(user).ReloadAsync();
        Assert.Equal(oldHash, user.PasswordHash);
        using var login = await LoginAsync(session.Email, password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        await db.Entry(user).ReloadAsync();
        Assert.NotEqual(oldHash, user.PasswordHash);
        Assert.Equal(stamp, user.SecurityStamp);
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(user, user.PasswordHash, password));
        using var me = await SendAuthorizedAsync(HttpMethod.Get, "/api/auth/me", session.Token);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    private async Task<UserSession>
        CreateUserAndLoginAsync(
            string password = "Password123")
    {
        var email =
            CreateEmail();

        await RegisterAsync(
            email,
            password);

        var loginResponse =
            await LoginAsync(
                email,
                password);

        Assert.Equal(
            HttpStatusCode.OK,
            loginResponse.StatusCode);

        var login =
            await ReadJsonAsync<LoginResponse>(
                loginResponse);

        Assert.NotNull(login);

        return new UserSession(
            email,
            password,
            login.UserId,
            login.AccessToken);
    }

    private async Task RegisterAsync(
        string email,
        string password)
    {
        var response =
            await _client.PostAsJsonAsync(
                "/api/auth/register",
                new RegisterRequest
                {
                    Name = "Test User",
                    Email = email,
                    Password = password,
                    ConfirmPassword = password
                });

        response.EnsureSuccessStatusCode();
    }

    private async Task<HttpResponseMessage>
        LoginAsync(
            string email,
            string password)
    {
        return await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest
            {
                Email = email,
                Password = password
            });
    }

    private async Task<HttpResponseMessage>
        SendAuthorizedAsync(
            HttpMethod method,
            string uri,
            string token,
            object? body = null)
    {
        using var request =
            new HttpRequestMessage(
                method,
                uri);

        request.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                token);

        if (body is not null)
        {
            request.Content =
                JsonContent.Create(
                    body,
                    options: JsonOptions);
        }

        return await _client.SendAsync(
            request);
    }

    private static async Task<T?>
        ReadJsonAsync<T>(
            HttpResponseMessage response)
    {
        return await response.Content
            .ReadFromJsonAsync<T>(
                JsonOptions);
    }

    private static string CreateEmail()
    {
        return
            $"test-{Guid.NewGuid():N}@example.com";
    }

    private sealed record UserSession(
        string Email,
        string Password,
        Guid UserId,
        string Token);
}
