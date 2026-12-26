using CentralChamados.Web.Dados;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CentralChamados.Web.Api;

public static class DocumentacaoDaApi
{
    public const string EsquemaDoToken = "Token";

    /// <summary>Define o título e faz o Swagger mostrar o botão Authorize, onde se cola o token.</summary>
    public static Task Configurar(
        OpenApiDocument documento, OpenApiDocumentTransformerContext contexto, CancellationToken cancelamento)
    {
        documento.Info.Title = "API da Central de Chamados";
        documento.Info.Description = "1. Em **POST /api/entrar**, clique em Try it out, informe e-mail e senha e clique em Execute.\n"
            + "2. Copie o `accessToken` da resposta.\n3. Clique em **Authorize**, cole o token e teste os outros endereços.";
        if (contexto.ApplicationServices.GetRequiredService<Demonstracao>().Ativa)
            documento.Info.Description += $"\n\nNa demonstração, use `{Demonstracao.Emails.Tecnico}` ou `{Demonstracao.Emails.Cliente}`, com a senha `{Demonstracao.Senha}`.";

        documento.Components ??= new OpenApiComponents();
        documento.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        documento.Components.SecuritySchemes[EsquemaDoToken] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer"
        };
        documento.Security =
        [
            new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(EsquemaDoToken, documento)] = [] }
        ];
        return Task.CompletedTask;
    }
}
