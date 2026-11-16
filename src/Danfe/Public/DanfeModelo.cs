namespace Direction.NFSe.Danfe;

/// <summary>
/// Modelo/leiaute do DANFSe a ser utilizado na geração do PDF.
/// </summary>
public enum DanfeModelo
{
    /// <summary>Leiaute padrão (nacional), usado por padrão para qualquer município.</summary>
    Padrao = 0,

    /// <summary>
    /// Leiaute no padrão do sistema Nota Control, utilizado por diversas prefeituras
    /// (ex.: Goiânia, Anápolis, Aparecida de Goiânia, Ribeirão Preto, entre outras).
    /// </summary>
    PadraoNotaControl = 1,

    /// <summary>
    /// Versão simplificada (exigida pelo SEBRAE): reproduz a página de impressão da consulta
    /// pública do Emissor Nacional (nfse.gov.br/ConsultaPublica/NFSe/Impressao), com os campos
    /// da NFS-e empilhados por seção. Não usa template HTML nem as opções de logo/versão.
    /// </summary>
    Simplificada = 2
}
