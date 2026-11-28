using Scalar.AspNetCore;
using Microsoft.EntityFrameworkCore;
using JobDrop.Infrastructure.Persistence;
using Serilog;
using Npgsql;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

// --- Logging ---
Log.Logger = new LoggerConfiguration()
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .CreateLogger();
builder.Host.UseSerilog();

// --- Core Services ---
builder.Services.AddControllers();

// Add Swagger Gen (Required for Scalar to find the document)
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    var info = new OpenApiInfo 
    { 
        Title = "JobDrop API", 
        Version = "v1",
        Description = "Spatial Career Dispatch & Recruitment Platform"
    };
    c.SwaggerDoc("v1", info);
});

// Register DbContext (With PostGIS Support)
builder.Services.AddDbContext<ApplicationDbContext>((sp, options) =>
{
    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    if (string.IsNullOrEmpty(connectionString))
    {
        throw new InvalidOperationException("Connection string 'DefaultConnection' is missing.");
    }
    
    options.UseNpgsql(connectionString, o => 
    {
        o.UseNetTopologySuite(); 
        o.EnableRetryOnFailure();
    });
});

// --- CORS ---
builder.Services.AddCors(options =>
{
    options.AddPolicy("DefaultPolicy", policy =>
    {
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
    });
});

// --- Health Checks ---
builder.Services.AddHealthChecks()
    .AddNpgSql(builder.Configuration.GetConnectionString("DefaultConnection")!);

var app = builder.Build();

// --- Middleware Pipeline ---
if (app.Environment.IsDevelopment())
{
    // Generates the swagger.json at /swagger/v1/swagger.json
    app.UseSwagger();
    
    // Map Scalar and point it to the correct Swagger endpoint
    app.MapScalarApiReference(options =>
    {
        options.WithOpenApiRoutePattern("/swagger/{documentName}/swagger.json");
    });
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseCors("DefaultPolicy");

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
