using Hangfire;
using Hangfire.SqlServer;
using Hangfire.Dashboard;
using Microsoft.Data.SqlClient;
using LAM.UserValidationService.Application.Interfaces;
using LAM.UserValidationService.Application.Services;
using LAM.UserValidationService.Infrastructure.ActiveDirectory;
using LAM.UserValidationService.Infrastructure.Repositories;
using LAM.UserValidationService.Infrastructure.SignalR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using LAM.UserValidationService.API.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "LAM User Validation API",
        Version = "v1"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Development: enter `dummy`. Production: enter your JWT access token."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});
builder.Services.AddSignalR();

builder.Services.Configure<UserValidationSettings>(
    builder.Configuration.GetSection(UserValidationSettings.SectionName));
builder.Services.AddSingleton(builder.Configuration);
builder.Services.AddScoped<IUserValidationRepository, SqlUserValidationRepository>();
builder.Services.AddScoped<IAdEmployeeLookup, LdapEmployeeLookup>();
builder.Services.AddScoped<IUserValidationProgressPublisher, UserValidationProgressPublisher>();
builder.Services.AddScoped<IUserValidationJob, UserValidationJob>();

var hangfireConnection = builder.Configuration.GetConnectionString("Hangfire")
    ?? builder.Configuration.GetConnectionString("UserValidation")
    ?? throw new InvalidOperationException(
        "ConnectionStrings:Hangfire or ConnectionStrings:UserValidation must be configured.");

builder.Services.AddHangfire(configuration => configuration
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UseSqlServerStorage(hangfireConnection, new SqlServerStorageOptions
    {
        CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
        SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
        QueuePollInterval = TimeSpan.FromSeconds(10)
    }));
builder.Services.AddHangfireServer(options =>
{
    options.WorkerCount = 2;
    options.Queues = ["default"];
});

if (builder.Environment.IsDevelopment())
{
    builder.Services
        .AddAuthentication("Bearer")
        .AddScheme<AuthenticationSchemeOptions, DummyBearerAuthenticationHandler>(
            "Bearer",
            _ => { });
}
else
{
    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.Authority = builder.Configuration["Authentication:Authority"];
            options.Audience = builder.Configuration["Authentication:Audience"];
            options.RequireHttpsMetadata = true;
        });
}
builder.Services.AddAuthorization();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "LAM User Validation API v1");
    });
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<UserValidationHub>("/hubs/user-validation");
app.MapHangfireDashboard("/hangfire", new DashboardOptions
{
    Authorization = [new LocalRequestsOnlyAuthorizationFilter()]
});
app.MapGet("/health/sql", async (
    IConfiguration configuration,
    CancellationToken cancellationToken) =>
{
    var connectionString = configuration.GetConnectionString("UserValidation");
    if (string.IsNullOrWhiteSpace(connectionString))
        return Results.Json(new { status = "Failed", error = "UserValidation connection string is missing" }, statusCode: 503);

    try
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1;";
        await command.ExecuteScalarAsync(cancellationToken);
        return Results.Json(new
        {
            status = "Healthy",
            database = connection.Database,
            dataSource = connection.DataSource
        });
    }
    catch (Exception exception)
    {
        return Results.Json(new
        {
            status = "Failed",
            error = exception.Message
        }, statusCode: 503);
    }
});

app.Run();
