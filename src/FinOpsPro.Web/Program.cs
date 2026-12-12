// Front-end do FinOps Pro: serve a SPA (wwwroot) que consome a API própria.
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var apiBaseUrl = (app.Configuration["ApiBaseUrl"] ?? "http://localhost:5100").TrimEnd('/');

// Endereço da API injetado no navegador (configurável por appsettings ou variável ApiBaseUrl).
app.MapGet("/config.js", () => Results.Text(
    $"window.FINOPS_CONFIG = {{ apiBaseUrl: {System.Text.Json.JsonSerializer.Serialize(apiBaseUrl)} }};",
    "application/javascript"));

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapFallbackToFile("index.html");

app.Run();
