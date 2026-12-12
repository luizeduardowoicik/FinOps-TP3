using System.Reflection;
using System.Security.Claims;
using System.Text.Json.Serialization;
using FinOpsPro.Api.Infra;
using FinOpsPro.Api.Integracoes.Ptax;
using FinOpsPro.Api.Seguranca;
using FinOpsPro.Api.Servicos;
using FinOpsPro.Data;
using FinOpsPro.Data.Seed;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---------------- Banco (EF Core + SQL Server) ----------------
var conexao = builder.Configuration.GetConnectionString("FinOps")
              ?? throw new InvalidOperationException("Configure ConnectionStrings:FinOps.");
builder.Services.AddDbContext<FinOpsDbContext>(o =>
    o.UseSqlServer(conexao, sql => sql.EnableRetryOnFailure(3)));

builder.Services.AddSingleton(TimeProvider.System);

// ---------------- Integração externa: PTAX do Banco Central ----------------
builder.Services.Configure<PtaxOptions>(builder.Configuration.GetSection(PtaxOptions.Secao));
builder.Services.AddHttpClient<PtaxClient>((sp, http) =>
{
    var opcoes = sp.GetRequiredService<IOptions<PtaxOptions>>().Value;
    http.BaseAddress = new Uri(opcoes.BaseUrl);
    http.Timeout = TimeSpan.FromSeconds(opcoes.TimeoutSegundos);
    http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    http.DefaultRequestHeaders.UserAgent.ParseAdd("FinOpsPro/1.0");
});

// ---------------- Regras de negócio (serviços) ----------------
builder.Services.AddScoped<CalendarioService>();
builder.Services.AddScoped<CambioService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<AdiantamentoService>();
builder.Services.AddScoped<PrestacaoService>();
builder.Services.AddScoped<RelatorioService>();
builder.Services.AddScoped<CadastroService>();
builder.Services.AddScoped<TokenService>();

// ---------------- Autenticação JWT + perfis ----------------
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.Secao));
var jwt = builder.Configuration.GetSection(JwtOptions.Secao).Get<JwtOptions>() ?? new JwtOptions();
using (var lf = LoggerFactory.Create(l => l.AddConsole()))
{
    builder.Services.AddSingleton(new ChaveJwt(JwtOptions.ResolverChave(jwt, builder.Environment, lf.CreateLogger("Jwt"))));
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Emissor,
            ValidateAudience = true,
            ValidAudience = jwt.Audiencia,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };
        o.Events = new JwtBearerEvents
        {
            OnChallenge = async ctx =>
            {
                ctx.HandleResponse();
                await Results.Problem(statusCode: 401, title: "Não autenticado",
                    detail: "Envie o cabeçalho Authorization: Bearer {token}. Faça login em POST /api/auth/login.")
                    .ExecuteAsync(ctx.HttpContext);
            },
            OnForbidden = ctx => Results.Problem(statusCode: 403, title: "Acesso negado",
                    detail: "Seu perfil não permite esta operação.")
                .ExecuteAsync(ctx.HttpContext)
        };
    });
builder.Services.AddAuthorization();

// O token é assinado com a mesma chave usada na validação.
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<ChaveJwt>((o, chave) => o.TokenValidationParameters.IssuerSigningKey = chave.Chave);

// ---------------- MVC, erros, CORS, Swagger ----------------
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<TratadorExcecoes>();

var origens = builder.Configuration.GetSection("Cors:Origens").Get<string[]>() ?? ["http://localhost:5080"];
builder.Services.AddCors(o => o.AddPolicy("web", p => p.WithOrigins(origens).AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "FinOps Pro API",
        Version = "v1",
        Description = "Despesas multimoeda, adiantamentos, prestações de contas, aprovações e vencimentos. " +
                      "Câmbio pela PTAX do Banco Central. Rotas marcadas [Público] não exigem token."
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Cole o token retornado por POST /api/auth/login."
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
            Array.Empty<string>()
        }
    });
    var xml = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xml)) c.IncludeXmlComments(xml);
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "FinOps Pro v1");
    c.DocumentTitle = "FinOps Pro — API";
});

app.UseCors("web");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

await InicializarBancoAsync(app);

app.Run();

// Aplica migrations e o seed idempotente na inicialização (pode ser desligado em Banco:AplicarMigracoesNaInicializacao).
static async Task InicializarBancoAsync(WebApplication app)
{
    if (!app.Configuration.GetValue("Banco:AplicarMigracoesNaInicializacao", true)) return;

    using var escopo = app.Services.CreateScope();
    var db = escopo.ServiceProvider.GetRequiredService<FinOpsDbContext>();
    var log = escopo.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Banco");

    if (!db.Database.GetMigrations().Any())
    {
        log.LogError("Nenhuma migration encontrada. Gere a inicial com: " +
                     "dotnet ef migrations add InicialFinOps --project src/FinOpsPro.Data --startup-project src/FinOpsPro.Api");
        return;
    }

    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(db);
    log.LogInformation("Banco pronto: migrations aplicadas e seed verificado.");
}
