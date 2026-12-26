using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using CentralChamados.Web.Api;
using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Email;
using CentralChamados.Web.Infra;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Banco de dados
builder.Services.AddDbContext<AppDbContext>(opcoes =>
    // Tenta de novo em falhas passageiras. O banco gratuito do Azure dorme e demora para acordar.
    opcoes.UseSqlServer(builder.Configuration.GetConnectionString("Padrao"), sql => sql.EnableRetryOnFailure()));

// Login, perfis e senhas
builder.Services
    .AddIdentity<Usuario, IdentityRole>(opcoes =>
    {
        // O tamanho protege mais do que exigir símbolos e maiúsculas.
        opcoes.Password.RequiredLength = 8;
        opcoes.Password.RequireDigit = false;
        opcoes.Password.RequireLowercase = false;
        opcoes.Password.RequireUppercase = false;
        opcoes.Password.RequireNonAlphanumeric = false;
        opcoes.Lockout.MaxFailedAccessAttempts = 5;
        opcoes.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders() // links de convite e de senha, que valem 24 horas
    .AddClaimsPrincipalFactory<FabricaDeClaims>()
    .AddSignInManager<GerenciadorDeLogin>()
    .AddErrorDescriber<ErrosDoIdentityEmPortugues>();

// Depois de trocar a senha ou desativar uma conta, as outras sessões caem em até 5 minutos.
builder.Services.Configure<SecurityStampValidatorOptions>(opcoes => opcoes.ValidationInterval = TimeSpan.FromMinutes(5));

builder.Services.ConfigureApplicationCookie(opcoes =>
{
    opcoes.LoginPath = "/Conta/Entrar";
    opcoes.AccessDeniedPath = "/erro/403";
    if (!builder.Environment.IsDevelopment())
        opcoes.Cookie.SecurePolicy = CookieSecurePolicy.Always; // o cookie do login só viaja por HTTPS
});

// As telas usam cookie. A API usa um token enviado no cabeçalho Authorization.
builder.Services.AddAuthentication().AddBearerToken(
    DocumentacaoDaApi.EsquemaDoToken, opcoes => opcoes.BearerTokenExpiration = TimeSpan.FromHours(1));

builder.Services.AddAntiforgery(opcoes =>
{
    if (!builder.Environment.IsDevelopment())
        opcoes.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});

// Toda página exige login, a não ser que tenha [AllowAnonymous].
// Assim, esquecer um atributo não deixa uma página exposta.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services
    .AddControllersWithViews(opcoes => opcoes.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()))
    .AddJsonOptions(opcoes => opcoes.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Documentação da API (OpenAPI), mostrada pelo Swagger em /swagger
builder.Services.ConfigureHttpJsonOptions(opcoes => opcoes.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi(opcoes => opcoes.AddDocumentTransformer(DocumentacaoDaApi.Configurar));

// Limite de envios por endereço, contra robôs. As consultas (GET) não contam.
var enviosPorMinuto = builder.Configuration.GetValue("Limites:EnviosPorMinuto", 30);
builder.Services.AddRateLimiter(opcoes =>
{
    opcoes.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opcoes.OnRejected = async (contexto, cancelamento) =>
    {
        contexto.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await contexto.HttpContext.Response.WriteAsync(
            "Muitos envios em pouco tempo. Aguarde um minuto e tente de novo.", cancelamento);
    };
    opcoes.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(contexto =>
        !HttpMethods.IsGet(contexto.Request.Method) && !HttpMethods.IsHead(contexto.Request.Method)
            ? RateLimitPartition.GetFixedWindowLimiter(
                contexto.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = enviosPorMinuto, Window = TimeSpan.FromMinutes(1) })
            : RateLimitPartition.GetNoLimiter("consultas"));
});

builder.Services.AddSingleton<Demonstracao>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ChamadoService>();
builder.Services.AddScoped<AvisoService>();
builder.Services.AddScoped<ClienteService>();
builder.Services.AddScoped<ConviteService>();
builder.Services.AddScoped<RelatorioService>();
builder.Services.AddScoped<RelatorioMensalService>();

builder.Services.AddSingleton<IEnviadorDeEmail, EnviadorSmtp>();
builder.Services.AddSingleton<FilaDeEmail>();
builder.Services.AddHostedService(servicos => servicos.GetRequiredService<FilaDeEmail>());

var app = builder.Build();
var mostrarSwagger = app.Configuration.GetValue<bool>("Api:MostrarSwagger");

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/erro/500");
    app.UseHsts();
}

// Páginas de erro amigáveis para as telas. A API responde só com o código e JSON.
app.UseWhen(
    contexto => !contexto.Request.Path.StartsWithSegments("/api"),
    telas => telas.UseStatusCodePagesWithReExecute("/erro/{0}"));

app.Use(async (contexto, proximo) =>
{
    var cabecalhos = contexto.Response.Headers;
    cabecalhos.XContentTypeOptions = "nosniff";
    cabecalhos["Referrer-Policy"] = "no-referrer"; // o link de senha não vaza para outros sites
    await proximo();
});

app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();

if (mostrarSwagger)
    app.UseSwaggerUI(opcoes => opcoes.SwaggerEndpoint("/openapi/v1.json", "Central de Chamados"));

app.UseAuthentication();
app.UseAuthorization();

// O token da API vale 1 hora. Esta conferência barra antes disso quem trocou a senha ou perdeu o acesso.
app.UseWhen(contexto => contexto.Request.Path.StartsWithSegments("/api"), api => api.Use(async (contexto, proximo) =>
{
    if (contexto.User.Identity?.IsAuthenticated == true
        && await contexto.RequestServices.GetRequiredService<SignInManager<Usuario>>()
            .ValidateSecurityStampAsync(contexto.User) is null)
    {
        contexto.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }
    await proximo();
}));

app.MapStaticAssets().AllowAnonymous(); // CSS e JavaScript precisam abrir na tela de login
if (mostrarSwagger)
    app.MapOpenApi().AllowAnonymous();

app.MapControllerRoute("padrao", "{controller=Painel}/{action=Index}/{id:int?}").WithStaticAssets();

if (app.Services.GetRequiredService<IEnviadorDeEmail>().Configurado && string.IsNullOrWhiteSpace(app.Configuration["Site:Endereco"]))
    throw new InvalidOperationException("Para enviar e-mails, informe também Site:Endereco, usado nos links.");

using (var escopo = app.Services.CreateScope())
{
    // Cria ou atualiza o banco ao iniciar. Com mais de um servidor, faça isso em um passo da publicação.
    if (app.Configuration.GetValue<bool>("Banco:AplicarMigracoes"))
        await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();

    await Inicializador.ExecutarAsync(escopo.ServiceProvider, app.Configuration);
}

app.Run();

public partial class Program; // deixa os testes iniciarem a aplicação
