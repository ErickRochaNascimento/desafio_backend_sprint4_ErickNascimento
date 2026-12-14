using System.Text;
using LocadoraAPI.Data;
using LocadoraAPI.Helpers;
using LocadoraAPI.IA;
using LocadoraAPI.Middleware;
using LocadoraAPI.Services;
using LocadoraAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

// ESSA É A LINHA QUE ESTAVA FALTANDO:
var builder = WebApplication.CreateBuilder(args);


// ── 1. Banco de Dados ──────────────────────────────────────────
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// ── 2. Configuração JWT ─────────────────────────────────────────
var jwtKey = builder.Configuration["Jwt:Key"]!;

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                                           Encoding.UTF8.GetBytes(jwtKey))
        };
    });

builder.Services.AddAuthorization();

// ── 3. Registro de Serviços (Injeção de Dependência) ───────────
builder.Services.AddScoped<JwtHelper>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUsuarioService, UsuarioService>();
builder.Services.AddScoped<IVeiculoService, VeiculoService>();
builder.Services.AddScoped<ILocacaoService, LocacaoService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IClienteService, ClienteService>();

// ── 3.1 IA (Sprint 08): assistente, insights e recomendação ────
// A chave do Google Gemini vem só da variável de ambiente Ia__ApiKey.
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<IProvedorIa, GeminiProvedorIa>();
builder.Services.AddScoped<ContextoSglService>();
builder.Services.AddScoped<IIaService, IaService>();

builder.Services.AddControllers();

// ── 4. Swagger com Suporte a Token ──────────────────────────────
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Locadora API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Digite 'Bearer ' seguido do token"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            new string[] {}
        }
    });
});

var app = builder.Build();

// ── 5. Pipeline de Execução (Middlewares) ───────────────────────
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// IMPORTANTE: Habilita o servidor a entregar os arquivos do frontend (HTML/JS)
// Sem cache no navegador: apos cada deploy, o front novo aparece na hora,
// sem precisar de Ctrl+F5 (evita pagina antiga guardada no cache).
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
        ctx.Context.Response.Headers.Pragma = "no-cache";
        ctx.Context.Response.Headers.Expires = "0";
    }
});

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

// Middleware de primeiro acesso (troca de senha obrigatória)
app.UseMiddleware<PrimeiroAcessoMiddleware>();

app.MapControllers();

app.Run();
