using System.ComponentModel.DataAnnotations;

namespace CentralChamados.Web.Dominio;

// Os números ficam gravados no banco. Não mude os que já existem.
public enum StatusChamado
{
    Aberto = 1,
    [Display(Name = "Em andamento")] EmAndamento = 2,
    [Display(Name = "Aguardando cliente")] AguardandoCliente = 5,
    Reaberto = 6,
    [Display(Name = "Concluído")] Concluido = 3,
    Cancelado = 4
}

public enum Prioridade
{
    Baixa = 1,
    [Display(Name = "Média")] Media = 2,
    Alta = 3,
    [Display(Name = "Crítica")] Critica = 4
}

/// <summary>Usado no ranking de problemas mais comuns.</summary>
public enum TipoDeProblema
{
    [Display(Name = "Computador ou notebook")] Computador = 1,
    [Display(Name = "Internet e rede")] Rede = 2,
    [Display(Name = "Impressora")] Impressora = 3,
    [Display(Name = "Programas e sistemas")] Sistema = 4,
    [Display(Name = "E-mail, contas e acessos")] Acesso = 5,
    [Display(Name = "Vírus, segurança e backup")] Seguranca = 6,
    [Display(Name = "Outro")] Outro = 7
}
