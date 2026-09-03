namespace Direction.NFSe.Danfe;

/// <summary>
/// Versão do leiaute do DANFSe (documento auxiliar) a ser utilizada na geração do PDF.
/// Aplica-se apenas ao <see cref="DanfeModelo.Padrao"/> — o <see cref="DanfeModelo.PadraoNotaControl"/>
/// possui leiaute próprio e não é afetado por esta opção.
/// </summary>
public enum DanfeVersao
{
    /// <summary>Leiaute da DANFSe na versão 1.0.</summary>
    V1_0 = 0,

    /// <summary>Leiaute da DANFSe na versão 2.0 (atual), usado por padrão.</summary>
    V2_0 = 1
}
