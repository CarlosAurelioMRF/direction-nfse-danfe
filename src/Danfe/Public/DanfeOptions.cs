namespace Direction.NFSe.Danfe;

/// <summary>
/// Opções para localizar template/arquivos auxiliares e ajustar comportamento.
/// </summary>
public sealed class DanfeOptions
{
    /// <summary>Font-Family usada na Danfe</summary>
    public string? FontFamily { get; init; }
    /// <summary>Tamanho da fonte padrão (pixels)</summary>
    public string? FontSize { get; init; }
    /// <summary>Tamanho da fonte dos headers (pixels)</summary>
    public string? FontSizeHeader { get; init; }
    /// <summary>Tamanho da fonte do QrCode (pixels)</summary>
    public string? FontSizeQrCode { get; init; }
    /// <summary>Path da logo da NFSe</summary>
    public string? LogoNFSePath { get; init; }
    /// <summary>Diretório base para resolução de paths relativos (default: AppContext.BaseDirectory).</summary>
    public string? BasePath { get; init; }

    /// <summary>Path completo do template HTML. Se nulo, usa {BasePath}/assets/templates/danfe.html</summary>
    public string? TemplatePath { get; init; }

    /// <summary>Path do CSV de estados. Se nulo, usa {BasePath}/assets/estados.csv</summary>
    public string? EstadosCsvPath { get; init; }

    /// <summary>Path do CSV de municípios. Se nulo, usa {BasePath}/assets/municipios.csv</summary>
    public string? MunicipiosCsvPath { get; init; }

    /// <summary>Se true, inicializa automaticamente o cache de municípios ao gerar o PDF.</summary>
    public bool AutoInitializeMunicipios { get; init; } = true;

    /// <summary>Modelo/leiaute do DANFSe a ser utilizado na geração do PDF (default: <see cref="DanfeModelo.Padrao"/>).</summary>
    public DanfeModelo Modelo { get; init; } = DanfeModelo.Padrao;

    /// <summary>
    /// Versão do leiaute do DANFSe (default: <see cref="DanfeVersao.V2_0"/>). Aplica-se apenas
    /// quando <see cref="Modelo"/> for <see cref="DanfeModelo.Padrao"/>.
    /// </summary>
    public DanfeVersao Versao { get; init; } = DanfeVersao.V2_0;

    /// <summary>
    /// Nome do sistema exibido no rodapé do template <see cref="DanfeModelo.PadraoNotaControl"/>
    /// (ex.: "Core - Emissão de Nota Fiscal"). O rodapé só é exibido quando
    /// <see cref="SistemaNome"/> e <see cref="SistemaUrl"/> estiverem ambos preenchidos.
    /// </summary>
    public string? SistemaNome { get; init; }

    /// <summary>
    /// URL do sistema exibida no rodapé do template <see cref="DanfeModelo.PadraoNotaControl"/>
    /// (ex.: "https://emissaonotafiscal.com.br/"). O rodapé só é exibido quando
    /// <see cref="SistemaNome"/> e <see cref="SistemaUrl"/> estiverem ambos preenchidos.
    /// </summary>
    public string? SistemaUrl { get; init; }

    /// <summary>
    /// Logo da empresa prestadora (PNG/JPEG), em base64 (apenas os dados da imagem, sem o
    /// prefixo "data:image/...;base64,"). Opcional — quando informada, é exibida ao lado dos
    /// dados do prestador no template <see cref="DanfeModelo.PadraoNotaControl"/>, com
    /// resolução máxima de 65x65 px (a imagem é redimensionada proporcionalmente para caber).
    /// </summary>
    public string? LogoEmpresaBase64 { get; init; }
}
