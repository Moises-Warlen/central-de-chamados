using CentralChamados.Web.Dominio;

namespace CentralChamados.Testes;

/// <summary>Regras do chamado, sem banco e sem tela.</summary>
public class ChamadoTestes
{
    private static readonly DateTime Agora = new(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);

    private static Chamado NovoChamado() => new("Sem internet", "Caiu hoje cedo", Prioridade.Alta, 1, "cliente", Agora);

    private static Chamado ChamadoAssumido()
    {
        var chamado = NovoChamado();
        chamado.Assumir("tecnico", Agora);
        return chamado;
    }

    [Fact]
    public void Chamado_novo_comeca_aberto_e_sem_tecnico()
    {
        var chamado = NovoChamado();

        Assert.Equal(StatusChamado.Aberto, chamado.Status);
        Assert.Null(chamado.TecnicoId);
    }

    [Fact]
    public void Assumir_coloca_em_andamento_com_o_tecnico()
    {
        var chamado = ChamadoAssumido();

        Assert.Equal(StatusChamado.EmAndamento, chamado.Status);
        Assert.Equal("tecnico", chamado.TecnicoId);
    }

    [Fact]
    public void Nao_assume_chamado_que_ja_tem_tecnico()
    {
        var chamado = ChamadoAssumido();

        Assert.Throws<RegraDeNegocioException>(() => chamado.Assumir("outro", Agora));
        Assert.Equal("tecnico", chamado.TecnicoId);
    }

    [Fact]
    public void Concluir_guarda_solucao_tempo_e_data()
    {
        var chamado = ChamadoAssumido();

        chamado.Concluir("tecnico", " Cabo trocado ", 45, Agora.AddHours(2));

        Assert.Equal(StatusChamado.Concluido, chamado.Status);
        Assert.Equal("Cabo trocado", chamado.Solucao);
        Assert.Equal(45, chamado.MinutosTrabalhados);
        Assert.Equal(Agora.AddHours(2), chamado.EncerradoEm);
    }

    [Fact]
    public void So_o_tecnico_responsavel_conclui()
    {
        var chamado = ChamadoAssumido();

        Assert.Throws<RegraDeNegocioException>(() => chamado.Concluir("outro", "Feito", 10, Agora));
        Assert.Equal(StatusChamado.EmAndamento, chamado.Status);
    }

    [Fact]
    public void Nao_conclui_chamado_que_ninguem_assumiu()
    {
        Assert.Throws<RegraDeNegocioException>(() => NovoChamado().Concluir("tecnico", "Feito", 10, Agora));
    }

    [Theory]
    [InlineData("", 10)]
    [InlineData("   ", 10)]
    [InlineData("Feito", 0)]
    [InlineData("Feito", -5)]
    public void Nao_conclui_sem_solucao_ou_sem_tempo(string solucao, int minutos)
    {
        Assert.Throws<RegraDeNegocioException>(() => ChamadoAssumido().Concluir("tecnico", solucao, minutos, Agora));
    }

    [Fact]
    public void Cliente_cancela_enquanto_esta_aberto()
    {
        var chamado = NovoChamado();

        chamado.Cancelar("cliente", Agora);

        Assert.Equal(StatusChamado.Cancelado, chamado.Status);
    }

    [Fact]
    public void Nao_cancela_depois_de_assumido()
    {
        Assert.Throws<RegraDeNegocioException>(() => ChamadoAssumido().Cancelar("cliente", Agora));
    }

    [Fact]
    public void Cliente_so_edita_antes_do_atendimento_e_o_tecnico_ate_encerrar()
    {
        var chamado = ChamadoAssumido();

        Assert.Throws<RegraDeNegocioException>(() => chamado.Editar("ana", ehTecnico: false, "Novo", "Texto", Prioridade.Baixa, Agora));
        chamado.Editar("ana", ehTecnico: true, " Novo ", "Texto", Prioridade.Baixa, Agora);
        Assert.Equal("Novo", chamado.Titulo);

        chamado.Concluir("tecnico", "Feito", 10, Agora);
        Assert.Throws<RegraDeNegocioException>(() => chamado.Editar("ana", ehTecnico: true, "Outro", "Texto", Prioridade.Baixa, Agora));
    }

    [Fact]
    public void Nao_comenta_em_chamado_encerrado()
    {
        var chamado = NovoChamado();
        chamado.Cancelar("cliente", Agora);

        Assert.Throws<RegraDeNegocioException>(() => chamado.Comentar("cliente", ehTecnico: false, "Oi", Agora));
    }

    [Fact]
    public void Resposta_do_cliente_retoma_o_atendimento()
    {
        var chamado = ChamadoAssumido();

        chamado.AguardarCliente("tecnico", "Pode ser hoje?", Agora);
        Assert.Equal(StatusChamado.AguardandoCliente, chamado.Status);

        chamado.Comentar("cliente", ehTecnico: false, "Pode", Agora);
        Assert.Equal(StatusChamado.EmAndamento, chamado.Status);
    }

    [Fact]
    public void Reabrir_volta_para_a_fila_e_a_nova_conclusao_soma_o_tempo()
    {
        var chamado = ChamadoAssumido();
        chamado.Concluir("tecnico", "Cabo trocado", 30, Agora);

        chamado.Reabrir("cliente", "Voltou a falhar", Agora);
        Assert.Equal((StatusChamado.Reaberto, null, null), (chamado.Status, chamado.TecnicoId, chamado.Solucao));

        chamado.Assumir("outro", Agora);
        chamado.Concluir("outro", "Switch trocado", 15, Agora);
        Assert.Equal(45, chamado.MinutosTrabalhados);
        Assert.Contains(chamado.Historico, e => e.Detalhe?.Contains("Cabo trocado") == true);
    }

    [Fact]
    public void So_reabre_chamado_encerrado()
    {
        Assert.Throws<RegraDeNegocioException>(() => ChamadoAssumido().Reabrir("cliente", "x", Agora));
    }

    [Fact]
    public void Transferir_muda_quem_pode_concluir()
    {
        var chamado = ChamadoAssumido();

        chamado.Transferir("tecnico", "outro", "Outro", Agora);

        Assert.Throws<RegraDeNegocioException>(() => chamado.Concluir("tecnico", "Feito", 10, Agora));
        chamado.Concluir("outro", "Feito", 10, Agora);
    }

    [Fact]
    public void Historico_diz_quem_mudou_e_guarda_o_valor_antigo()
    {
        var chamado = NovoChamado();

        chamado.Editar("ana", ehTecnico: false, "Sem Wi-Fi", chamado.Descricao, Prioridade.Critica, Agora.AddMinutes(5));

        Assert.Equal(
            ["abriu o chamado", "mudou o título", "mudou a prioridade de Alta para Crítica"],
            chamado.Historico.Select(e => e.Acao));
        var titulo = chamado.Historico.ElementAt(1);
        Assert.Equal(("ana", "Antes: Sem internet", Agora.AddMinutes(5)), (titulo.AutorId, titulo.Detalhe, titulo.CriadoEm));
    }

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    [Fact]
    public void Anexa_arquivo_aceito_e_guarda_so_o_nome()
    {
        var chamado = NovoChamado();

        chamado.Anexar("cliente", @"C:\Users\ana\foto.PNG", Png, 0, Agora);

        var anexo = Assert.Single(chamado.Anexos);
        Assert.Equal(("foto.PNG", "image/png"), (anexo.Nome, anexo.Tipo));
    }

    [Theory]
    [InlineData("pagina.html")] // extensão não aceita
    [InlineData("foto.jpg")]    // extensão não combina com o conteúdo
    public void Recusa_arquivo_de_outro_tipo(string nome)
    {
        Assert.Throws<RegraDeNegocioException>(() => NovoChamado().Anexar("cliente", nome, Png, 0, Agora));
    }

    [Fact]
    public void Recusa_arquivo_grande_vazio_ou_acima_da_quantidade()
    {
        var grande = new byte[Anexo.TamanhoMaximo + 1];
        Png.CopyTo(grande, 0);

        Assert.Throws<RegraDeNegocioException>(() => NovoChamado().Anexar("cliente", "a.png", grande, 0, Agora));
        Assert.Throws<RegraDeNegocioException>(() => NovoChamado().Anexar("cliente", "a.png", [], 0, Agora));
        Assert.Throws<RegraDeNegocioException>(() =>
            NovoChamado().Anexar("cliente", "a.png", Png, Anexo.MaximoPorChamado, Agora));
    }
}
