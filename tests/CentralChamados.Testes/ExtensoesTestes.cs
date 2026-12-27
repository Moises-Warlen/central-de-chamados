using CentralChamados.Web.Infra;

namespace CentralChamados.Testes;

public class ExtensoesTestes
{
    [Theory]
    [InlineData(20, "0h20")]
    [InlineData(60, "1h00")]
    [InlineData(95, "1h35")]
    public void Minutos_viram_horas(int minutos, string esperado)
    {
        Assert.Equal(esperado, minutos.EmHoras());
    }
}