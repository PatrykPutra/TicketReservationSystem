using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using System.Text;
using TicketReservationSystem.API.Helpers;
using TicketReservationSystem.API.Middleware;
using TicketReservationSystem.Application;
using TicketReservationSystem.Application.Authentication;
using TicketReservationSystem.Infrastructure;
using TicketReservationSystem.Infrastructure.Persistence;
using TicketReservationSystem.Infrastructure.Services.InMemory;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.Configure<RouteOptions>(options =>
{
    options.LowercaseUrls = true;
    options.LowercaseQueryStrings = true;
});

var jwtSettings = builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>()
    ?? throw new InvalidOperationException("JWT settings not configured");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidAudience = jwtSettings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Key)),
        };
    });

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddScoped<IStripeHelperService, StripeHelperService>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("DefaultPolicy", configuration =>
    {
        configuration.AllowAnyMethod()
        .AllowAnyHeader()
        .AllowAnyOrigin();
        //.WithOrigins("http://localhost:5500");
    });
});

// to make scalar send requests over https
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    //https://learn.microsoft.com/en-us/azure/container-apps/dotnet-overview#define-x-forwarded-headers
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

using var scope = app.Services.CreateScope();
var dbContext = scope.ServiceProvider.GetService<ApplicationDbContext>();

var pendingMigrations = dbContext?.Database.GetPendingMigrations();
if (pendingMigrations?.Any() == true)
{
    dbContext?.Database.Migrate();
}

if (dbContext?.Database.CanConnect() == true)
{
    var seeder = scope.ServiceProvider.GetRequiredService<InMemorySeeder>();
    await seeder.SeedAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapOpenApi(); // Just for demonstration purposes, remove this line in production
app.UseForwardedHeaders(); // to make scalar send requests over https
app.MapScalarApiReference();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseCors("DefaultPolicy");
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

