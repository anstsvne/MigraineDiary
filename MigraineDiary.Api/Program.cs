using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using System.Text;
using System.Text.Json.Serialization;
using MigraineDiary.Api.Auth;
using MigraineDiary.Api.Data;
using MigraineDiary.Api.Entities;
using MigraineDiary.Api.Exceptions;
using MigraineDiary.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString(
            "Postgres")));

builder.Services.Configure<JwtOptions>(
    builder.Configuration.GetSection(
        JwtOptions.SectionName));

var jwt =
    builder.Configuration
        .GetSection(
            JwtOptions.SectionName)
        .Get<JwtOptions>()
    ?? throw new InvalidOperationException(
        "JWT configuration is required.");

if (Encoding.UTF8.GetByteCount(
        jwt.Secret) < 32)
{
    throw new InvalidOperationException(
        "Jwt:Secret must contain at least 32 bytes.");
}

builder.Services
    .AddAuthentication(
        JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwt.Issuer,

                ValidateAudience = true,
                ValidAudience = jwt.Audience,

                ValidateIssuerSigningKey = true,

                IssuerSigningKey =
                    new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(
                            jwt.Secret)),

                ValidateLifetime = true,

                ClockSkew =
                    TimeSpan.FromSeconds(30),

                NameClaimType =
                    ClaimTypes.Name,

                RoleClaimType =
                    ClaimTypes.Role
            };

        options.Events =
            new JwtBearerEvents
            {
                OnTokenValidated =
                    async context =>
                    {
                        var userIdValue =
                            context.Principal?
                                .FindFirstValue(
                                    ClaimTypes.NameIdentifier);

                        if (!Guid.TryParse(
                            userIdValue,
                            out var userId))
                        {
                            context.Fail(
                                "Invalid user identifier.");

                            return;
                        }

                        var dbContext =
                            context.HttpContext
                                .RequestServices
                                .GetRequiredService<AppDbContext>();

                        if (!Guid.TryParse(context.Principal?.FindFirstValue("security_stamp"), out var stamp) || stamp == Guid.Empty)
                        {
                            context.Fail("Invalid security stamp.");
                            return;
                        }

                        var userExists =
                            await dbContext.Users
                                .AsNoTracking()
                                .AnyAsync(
                                    user =>
                                        user.Id == userId && user.SecurityStamp == stamp,
                                    context.HttpContext
                                        .RequestAborted);

                        if (!userExists)
                        {
                            context.Fail(
                                "User session is no longer valid.");
                        }
                    }
            };
    });

builder.Services.AddAuthorization();

var rateLimitingEnabled = builder.Configuration.GetValue("RateLimiting:Enabled", true);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers["Retry-After"] =
                Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
                    .ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        var response = ApiErrorResponseFactory.Create(
            context.HttpContext, StatusCodes.Status429TooManyRequests,
            "too_many_requests", "Слишком много запросов. Повторите попытку позже.");
        await context.HttpContext.Response.WriteAsJsonAsync(response, cancellationToken);
    };

    void AddPolicy(string name, int limit, bool byUser)
    {
        options.AddPolicy(name, context =>
        {
            var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var key = byUser && context.User.Identity?.IsAuthenticated == true && userId != null
                ? "user:" + userId : "ip:" + ip;
            return rateLimitingEnabled
                ? RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = limit,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                })
                : RateLimitPartition.GetNoLimiter(key);
        });
    }

    AddPolicy("auth-login", 10, false);
    AddPolicy("auth-register", 5, false);
    AddPolicy("auth-change-password", 5, true);
    AddPolicy("auth-delete", 5, true);
});

builder.Services.AddScoped<
    IPasswordHasher<User>,
    PasswordHasher<User>>();

builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<MigraineAttackService>();
builder.Services.AddScoped<SymptomService>();
builder.Services.AddScoped<TriggerService>();
builder.Services.AddScoped<MedicationService>();
builder.Services.AddScoped<VitalMeasurementService>();
builder.Services.AddScoped<DataExportService>();

builder.Services.AddExceptionHandler<
    ApiExceptionHandler>();

builder.Services.AddProblemDetails();

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions
            .Converters
            .Add(
                new JsonStringEnumConverter());
    });

builder.Services.Configure<
    ApiBehaviorOptions>(options =>
    {
        options.InvalidModelStateResponseFactory =
            context =>
            {
                var errors =
                    context.ModelState
                        .Where(x =>
                            x.Value is not null &&
                            x.Value.Errors.Count > 0)
                        .ToDictionary(
                            x => x.Key,

                            x => x.Value!.Errors
                                .Select(error =>
                                    string.IsNullOrWhiteSpace(
                                        error.ErrorMessage)
                                        ? "Некорректное значение."
                                        : error.ErrorMessage)
                                .ToArray());

                var response =
                    ApiErrorResponseFactory.Create(
                        context.HttpContext,
                        StatusCodes.Status400BadRequest,
                        "validation_error",
                        "Запрос содержит некорректные данные.",
                        errors);

                return new BadRequestObjectResult(
                    response);
            };
    });

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition(
        "Bearer",
        new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type =
                SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In =
                ParameterLocation.Header,
            Description =
                "Введите JWT access token"
        });

    options.AddSecurityRequirement(
        new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference =
                        new OpenApiReference
                        {
                            Type =
                                ReferenceType.SecurityScheme,

                            Id =
                                "Bearer"
                        }
                },
                Array.Empty<string>()
            }
        });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseExceptionHandler();

app.UseStatusCodePages(
    async context =>
    {
        var httpContext =
            context.HttpContext;

        var response =
            ApiErrorResponseFactory
                .CreateForStatus(
                    httpContext,
                    httpContext.Response.StatusCode);

        await httpContext.Response
            .WriteAsJsonAsync(
                response,
                httpContext.RequestAborted);
    });

app.UseHttpsRedirection();

app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();

app.Run();

public partial class Program
{
}
