using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Direction.NFSe.Danfe;

public sealed class DanfeHtmlRenderer
{
    private const string TransparentPixelBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR4nGNgYAAAAAMAASsJTYQAAAAASUVORK5CYII=";

    public const string PreviewNotice = "PRÉ-VISUALIZAÇÃO - DOCUMENTO SEM VALOR FISCAL E SEM VALIDADE JURÍDICA";

    private const string PreviewAccessKey = "PRÉ-VISUALIZAÇÃO: NFS-E AINDA NÃO EMITIDA";

    // Mesmo estilo das marcas CANCELADA/SUBSTITUÍDA, com fonte menor para caber o texto mais longo.
    private const string PreviewWatermarkDiv = @"<div style=""
              position:absolute;
              top:50%;
              left:50%;
              display:inline-block;
              -webkit-transform: translate(-50%, -50%) rotate(-30deg);
              transform: translate(-50%, -50%) rotate(-30deg);
              -webkit-transform-origin: 50% 50%;
              transform-origin: 50% 50%;
              font-size:64px;
              font-weight:800;
              line-height:1.1;
              text-align:center;
              color: rgba(200,0,0,0.18);
              border: 8px solid rgba(200,0,0,0.18);
              padding: 20px 40px;
              text-transform:uppercase;
              z-index:9999;
              pointer-events:none;
              white-space:nowrap;"">
                          PRÉ-VISUALIZAÇÃO<br/>SEM VALOR FISCAL
              </div>";

    private readonly string _basePath;
    private readonly DanfeOptions _options;

    public DanfeHtmlRenderer(DanfeOptions options)
    {
        _options = options ?? new DanfeOptions();
        _basePath = _options.BasePath ?? AppContext.BaseDirectory;
    }

    private string ResolveTemplatePath()
    {
        if (_options.TemplatePath != null)
            return _options.TemplatePath;

        var fileName = _options.Modelo switch
        {
            DanfeModelo.PadraoNotaControl => "danfe-nota-control.html",
            _ => _options.Versao == DanfeVersao.V1_0 ? "danfe.html" : "danfe-v2.html"
        };
        return Path.Combine(_basePath, "assets", "templates", fileName);
    }

    public (string Html, IReadOnlyList<DanfeWarning> Warnings) RenderInternal(NFSeSchema nfse, DanfeEnvironment environment, DanfeStatus status)
    {
        return Render(nfse, environment, status);
    }
    public (string Html, IReadOnlyList<DanfeWarning> Warnings) Render(NFSeSchema nfse, DanfeEnvironment environment, DanfeStatus status)
    {
        if (nfse == null) throw new ArgumentNullException(nameof(nfse));
        if (nfse.infNFSe == null) throw new ArgumentException("NFSe.infNFSe não pode ser nulo", nameof(nfse));

        var warnings = new DanfeWarningCollector();

        var isProd = environment == DanfeEnvironment.Production;

        // Pré-visualização: a NFS-e ainda não existe, então o documento avisa que não tem valor nenhum.
        var isPreview = status == DanfeStatus.Previa;

        var validade = isPreview ? PreviewNotice : isProd ? "" : "NFS-e SEM VALIDADE JURÍDICA";

        // Root shortcuts (evita repetir cadeia e facilita paths)
        var inf = nfse.infNFSe;
        var dps = inf.DPS;
        var infDps = dps?.InfDPS;
        var valores = inf.valores;

        // Campos básicos (se algum deles for crítico e estiver nulo, melhor lançar)
        if (dps == null) throw new ArgumentException("NFSe.infNFSe.DPS não pode ser nulo", nameof(nfse));
        if (infDps == null) throw new ArgumentException("NFSe.infNFSe.DPS.InfDPS não pode ser nulo", nameof(nfse));
        if (string.IsNullOrWhiteSpace(inf.Id)) throw new ArgumentException("NFSe.infNFSe.Id não pode ser nulo/vazio", nameof(nfse));

        var templatePath = ResolveTemplatePath();
        var template = File.ReadAllText(templatePath, Encoding.UTF8);

        string numeroNfse = inf.nNFSe ?? "";
        string numeroDps = infDps.nDPS;
        string serieDps = infDps.serie.ToString();

        DateTime? competencia = Helper.TryParseDate(infDps.dCompet);
        if (!competencia.HasValue) warnings.FieldMissing("dCompet", "infNFSe.DPS.InfDPS.dCompet", "-");

        DateTime? dhEmissaoNfs = inf.dhProc;
        if (!dhEmissaoNfs.HasValue) warnings.FieldMissing("dhProc", "infNFSe.dhProc", "-");

        DateTime? dhEmissaoDps = Helper.TryParseDateTime(infDps.dhEmi);
        if (!dhEmissaoDps.HasValue) warnings.FieldMissing("dhEmi", "infNFSe.DPS.InfDPS.dhEmi", "-");

        decimal vServico = infDps.valores?.vServPrest?.vServ ?? 0m;
        if (infDps.valores?.vServPrest?.vServ == null) warnings.FieldMissing("vServPrest.vServ", "infNFSe.DPS.InfDPS.valores.vServPrest.vServ", "0,00");

        decimal vDescCond = infDps.valores?.vDescCondIncond?.vDescCond ?? 0M;
        decimal vDescIncond = infDps.valores?.vDescCondIncond?.vDescIncond ?? 0M;

        string chaveAcesso = isPreview ? PreviewAccessKey : inf.Id!.Substring(3);
        if (string.IsNullOrWhiteSpace(chaveAcesso)) warnings.FieldMissing("chaveAcesso", "infNFSe.Id", string.Empty);

        var ptBR = new CultureInfo("pt-BR");

        // Tributação (se ficar vazio, warning)
        var cTribNac = infDps.serv?.cServ?.cTribNac;
        var xTribNac = inf.xTribNac;

        var cTribNacFormatado = Regex.Replace(cTribNac ?? string.Empty, @"(\d{2})(\d{2})(\d{2})", "$1.$2.$3");
        var descricaoTributoNacional = $"{cTribNacFormatado} - {xTribNac}";

        if (string.IsNullOrWhiteSpace(cTribNac) && string.IsNullOrWhiteSpace(xTribNac)) warnings.FieldMissing("cTribNac/xTribNac", "infNFSe.DPS.InfDPS.serv.cServ.cTribNac | infNFSe.xTribNac", "-");

        var cTribMun = infDps.serv?.cServ?.cTribMun;
        var xTribMun = inf.xTribMun;

        var descricaoTributoMunicipal = string.IsNullOrWhiteSpace(cTribMun) ? (xTribMun ?? string.Empty) : $"{cTribMun} - {xTribMun}";

        if (string.IsNullOrWhiteSpace(descricaoTributoMunicipal)) warnings.FieldMissing("cTribMun/xTribMun", "infNFSe.DPS.InfDPS.serv.cServ.cTribMun | infNFSe.xTribMun", "-");

        // QRCode
        string url = $"https://www.{(isProd ? "" : "producaorestrita.")}nfse.gov.br/ConsultaPublica/?tpc=1&chave={chaveAcesso}";
        // Na pré-visualização não há chave de acesso: nada de QR Code nem link de consulta, que levariam a uma nota inexistente.
        var imgQrCodeSrc = isPreview
            ? $"data:image/png;base64,{TransparentPixelBase64}"
            : $"data:image/png;base64,{Convert.ToBase64String(Helper.GetQrCode(url))}";
        var linkConsultaNacional = isPreview
            ? $"<span style=\"color:#c00000; font-weight:bold;\">{PreviewNotice}</span>"
            : $"Consulte a NFSe em <a href=\"{url}\">{url}</a>.";

        // Municípios (auto init)
        if (_options.AutoInitializeMunicipios)
        {
            var basePath = _options.BasePath ?? AppContext.BaseDirectory;
            var estados = _options.EstadosCsvPath ?? Path.Combine(basePath, "assets", "estados.csv");
            var municipios = _options.MunicipiosCsvPath ?? Path.Combine(basePath, "assets", "municipios.csv");
            MunicipiosIbge.Initialize(estados, municipios);
        }

        // Município prestador
        var cLocPrest = infDps.serv?.locPrest?.cLocPrestacao;
        var municipioPrestador = cLocPrest != null ? MunicipiosIbge.GetMunicipio(cLocPrest) : null;
        if (cLocPrest == null)
            warnings.FieldMissing("cLocPrestacao", "infNFSe.DPS.InfDPS.serv.locPrest.cLocPrestacao", "-");
        else if (municipioPrestador == null)
            warnings.MunicipioNotFound("infNFSe.DPS.InfDPS.serv.locPrest.cLocPrestacao");

        var cLocIncid = inf.cLocIncid;
        var municpioISSQN = cLocIncid != null ? MunicipiosIbge.GetMunicipio(Int32.Parse(cLocIncid)) : null;
        if (cLocPrest == null)
            warnings.FieldMissing("cLocIncid", "infNFSe.cLocIncid", "-");
        else if (municpioISSQN == null)
            warnings.MunicipioNotFound("infNFSe.cLocIncid");

        // Município emitente (quem está emitindo/carimbando a NFS-e) — usado para a logo
        // e o nome da prefeitura, e não o município de prestação do serviço (que pode ser
        // outra cidade, ex.: prestador de Goiânia emitindo para tomador de outro município).
        var municipioEmitente = MunicipiosIbge.GetMunicipio(infDps.cLocEmi);

        var logoBase64 = GetLogoMunicipio(municipioEmitente);

        // Logo da nfse
        var logoNfse = _options.LogoNFSePath != null ? Helper.GetLogo(_options.LogoNFSePath) : Helper.GetLogo(Path.Combine(_basePath, "assets", "logos", "nfse.png"));

        // Caminhos/valores auxiliares
        int? tpRetIssqn = infDps.valores?.trib?.tribMun?.tpRetISSQN;
        if (tpRetIssqn == null || tpRetIssqn.Value == 0) //verificação necessária pois alguns xml simplesmente não preenchem o BM
            tpRetIssqn = infDps.valores?.trib?.tribMun?.BM?.tpRetISSQN;
        int? opSimpNac = infDps.prest?.regTrib?.opSimpNac;
        int? tpRetPisCofins = infDps.valores?.trib?.tribFed?.piscofins?.tpRetPisCofins;

        decimal? vAliqAplic = valores?.pAliqAplic;
        decimal? vIssqn = valores?.vISSQN;
        decimal? vLiq = valores?.vLiq;
        decimal? vIRRF = infDps.valores?.trib?.tribFed?.vRetIRRF;
        decimal? vCOFINS = infDps.valores?.trib?.tribFed?.piscofins?.vCofins;  //passou a armazenar somente valores não retidos de COFINS, a partir de março de 2026
        decimal? vPIS = infDps.valores?.trib?.tribFed?.piscofins?.vPis; //passou a armazenar somente valores não retidos de PIS, a partir de março de 2026
        decimal? vCP = infDps.valores?.trib?.tribFed?.vRetCP;
        decimal? vCSLL = infDps.valores?.trib?.tribFed?.vRetCSLL;

        decimal? vTotTribFed = infDps.valores?.trib?.totTrib?.vTotTrib?.vTotTribFed;
        if (vTotTribFed == null || (vTotTribFed.HasValue && vTotTribFed.Value == 0M)) //nem sempre o objeto totalizador é informado no xml
            vTotTribFed = (vIRRF ?? 0M) + (vPIS ?? 0M) + (vCOFINS ?? 0M) + (vCP ?? 0M) + (vCSLL ?? 0M);

        decimal vTotalRetFed = (vIRRF ?? 0M) + (vCP ?? 0M) + (vCSLL ?? 0M);
        decimal vDebPisCofins = (vPIS ?? 0M) + (vCOFINS ?? 0M);

        // Verifica se a NFSe está cancelada (a marca d'água da pré-visualização usa o mesmo espaço do template)
        var isCancelled = status == DanfeStatus.Cancelada;
        string canceladaDiv = isPreview ? PreviewWatermarkDiv : isCancelled
            ? @"<div style=""
              position:absolute;
              top:50%;
              left:50%;
              display:inline-block;                 /* importante */
              -webkit-transform: translate(-50%, -50%) rotate(-30deg);
              transform: translate(-50%, -50%) rotate(-30deg);
              -webkit-transform-origin: 50% 50%;
              transform-origin: 50% 50%;
              font-size:96px;
              font-weight:800;
              color: rgba(200,0,0,0.18);
              border: 8px solid rgba(200,0,0,0.18);
              padding: 20px 40px;
              text-transform:uppercase;
              z-index:9999;
              pointer-events:none;
              white-space:nowrap;"">
                          CANCELADA
              </div>"
            : string.Empty;

        // Verifica se a NFSe foi substituída e não cancelada
        var isSubstituida = status == DanfeStatus.Substituida;
        string substituidaDiv = isSubstituida
            ? @"<div style=""
              position:absolute;
              top:50%;
              left:50%;
              display:inline-block;                 /* importante */
              -webkit-transform: translate(-50%, -50%) rotate(-30deg);
              transform: translate(-50%, -50%) rotate(-30deg);
              -webkit-transform-origin: 50% 50%;
              transform-origin: 50% 50%;
              font-size:96px;
              font-weight:800;
              color: rgba(200,0,0,0.18);
              border: 8px solid rgba(200,0,0,0.18);
              padding: 20px 40px;
              text-transform:uppercase;
              z-index:9999;
              pointer-events:none;
              white-space:nowrap;"">
                          SUBSTITUÍDA
              </div>"
            : string.Empty;

        bool hasTomador = infDps.toma != null;
        bool hasIntermediario = infDps.interm != null;
        bool hasDestinatario = infDps.IBSCBS?.dest != null;
        bool isDestinatarioProprioTomador = infDps.IBSCBS?.indDest == 0;

        var logoEmpresaBase64 = string.IsNullOrWhiteSpace(_options.LogoEmpresaBase64) ? null : _options.LogoEmpresaBase64;
        bool hasLogoEmpresa = logoEmpresaBase64 != null;

        // Totais aproximados dos tributos (Lei nº 12.741/2012) calculados antecipadamente
        // para poderem ser anexados ao texto de INF_COMPLEMENTARES_V2 (danfe-v2.html) e
        // também mesclados no mapa mais abaixo para as tags {{TOT_FED}}/{{TOT_EST}}/{{TOT_MUN}}.
        var totaisTributosMap = BuildTotaisTributosMap(infDps, ptBR, warnings);
        var totaisAproximadosTexto =
            $"Totais aproximados dos Tributos cfe. Lei n° 12.741/2012: Federais: {totaisTributosMap["{{TOT_FED}}"]}; " +
            $"Estaduais: {totaisTributosMap["{{TOT_EST}}"]}; Municipais: {totaisTributosMap["{{TOT_MUN}}"]};";

        var infComplementaresV2 = Helper.BuildInfComplementaresControl(inf.xOutInf, infDps.serv, infDps.subst);
        infComplementaresV2 = infComplementaresV2 == "-"
            ? totaisAproximadosTexto
            : $"{infComplementaresV2}<br/>{totaisAproximadosTexto}";

        if (isPreview)
        {
            infComplementaresV2 = $"{linkConsultaNacional}<br/>{infComplementaresV2}";
        }

        // Monta mapa de placeholders (agora com warnings)
        var map = new Dictionary<string, string>
        {
            // Cancelada
            ["{{NFSE_CANCELADA_DIV}}"] = canceladaDiv,
            // Substituída
            ["{{NFSE_SUBSTITUIDA_DIV}}"] = substituidaDiv,
            // Fonts
            // O leiaute v2.0 segue a tipografia do DANFSe do portal nacional (Arial), diferente
            // do padrão histórico (Verdana) usado pelo leiaute v1.0/nota-control.
            ["{{FONT_FAMILY}}"] = _options.FontFamily ?? (_options.Versao == DanfeVersao.V2_0 && _options.Modelo == DanfeModelo.Padrao
                ? "Arial, Helvetica, sans-serif;"
                : "Verdana, Helvetica, sans-serif;"),
            ["{{FONT_SIZE}}"] = _options.FontSize ?? (_options.Versao == DanfeVersao.V2_0 && _options.Modelo == DanfeModelo.Padrao
                ? "11px;"
                : "12px;"),
            ["{{FONT_SIZE_HEADER}}"] = _options.FontSize ?? "13px;",
            ["{{FONT_SIZE_QRCODE}}"] = _options.FontSize ?? "11px;",
            // Logos
            ["{{NFSE_LOGO}}"] = logoNfse ?? TransparentPixelBase64,
            ["{{PREFEITURA_LOGO}}"] = logoBase64 ?? TransparentPixelBase64,
            ["{{LOGO_NAME}}"] = DanfeFallback.OrDash(municipioEmitente?.LogoName, warnings, fieldName: "LogoName", path: "MunicipiosIbge.GetMunicipio(cLocEmi).LogoName"),
            // Logo da empresa prestadora (danfe-nota-control.html), opcional via DanfeOptions.LogoEmpresaBase64.
            ["{{LOGO_EMPRESA}}"] = logoEmpresaBase64 ?? TransparentPixelBase64,

            // Cabeçalho
            ["{{VALIDADE_JURIDICA}}"] = validade,
            ["{{CHAVE_ACESSO}}"] = DanfeFallback.OrDash(chaveAcesso, warnings, fieldName: "chaveAcesso", path: "infNFSe.Id"),

            // QrCode
            ["{{QRCODE_SRC}}"] = imgQrCodeSrc,

            // Dados NFSe / DPS
            ["{{NUMERO_NFSE}}"] = numeroNfse,
            ["{{NUMERO_DPS}}"] = DanfeFallback.OrDash(numeroDps, warnings, "nDPS", "infNFSe.DPS.InfDPS.nDPS"),
            ["{{SERIE_DPS}}"] = DanfeFallback.OrDash(serieDps, warnings, "serie", "infNFSe.DPS.InfDPS.serie"),
            ["{{SERIE_DPS_DESC}}"] = GetDescricaoSerieDps(infDps.serie),
            ["{{SERIE_DPS_DESCRICAO}}"] = GetDescricaoSerieDps(infDps.serie),
            ["{{COMPETENCIA}}"] = competencia?.ToString("dd/MM/yyyy") ?? DanfeFallback.OrDash(null, warnings, "dCompet", "infNFSe.DPS.InfDPS.dCompet"),
            ["{{DATA_HORA_EMISSAO}}"] = dhEmissaoNfs?.ToString("dd/MM/yyyy HH:mm:ss") ?? DanfeFallback.OrDash(null, warnings, "dhProc", "infNFSe.dhProc"),
            ["{{DATA_HORA_EMISSAO_DPS}}"] = dhEmissaoDps?.ToString("dd/MM/yyyy HH:mm:ss") ?? DanfeFallback.OrDash(null, warnings, "dhEmi", "infNFSe.DPS.InfDPS.dhEmi"),
            ["{{DATA_EMISSAO_DPS}}"] = dhEmissaoDps?.ToString("dd/MM/yyyy") ?? DanfeFallback.OrDash(null, warnings, "dhEmi", "infNFSe.DPS.InfDPS.dhEmi"),

            // Cabeçalho (danfe-v2.html): ambiente/situação/finalidade, exibidos com o mesmo
            // valor bruto do XML (sem tradução), tal como no leiaute de referência da v2.0.
            ["{{AMBIENTE_GERADOR}}"] = inf.ambGer.ToString(),
            ["{{TIPO_AMBIENTE}}"] = infDps.tpAmb.ToString(),
            ["{{SITUACAO_NFSE}}"] = GetDescricaoSituacaoNfse(status),
            ["{{FINALIDADE_NFSE}}"] = GetDescricaoFinalidade(infDps.IBSCBS?.finNFSe),

            // Prestador
            ["{{PREST_SERV}}"] = GetDescricaoEmitente(infDps.tpEmit),
            ["{{EMITENTE_NFSE_RESUMIDO}}"] = GetDescricaoEmitenteCurto(infDps.tpEmit),
            ["{{PREST_CNPJ}}"] = !string.IsNullOrEmpty(infDps.prest?.CPF) ? DanfeFallback.OrDash(Helper.FormatCpf(infDps.prest?.CPF), warnings, fieldName: "CNPJ Prestador", path: "infNFSe.DPS.InfDPS.prest.CPF")
                : DanfeFallback.OrDash(Helper.FormatCnpj(infDps.prest?.CNPJ), warnings, fieldName: "CNPJ Prestador", path: "infNFSe.DPS.InfDPS.prest.CNPJ"),
            ["{{PREST_IM}}"] = DanfeFallback.OrDash(infDps.prest?.IM, warnings, "IM Prestador", "infNFSe.DPS.InfDPS.prest.IM"),
            ["{{PREST_RAZAO}}"] = DanfeFallback.OrDash(inf.emit?.xNome, warnings, "xNome Prestador", "infNFSe.emit.xNome"),
            ["{{PREST_ENDERECO}}"] = DanfeFallback.OrDash(Helper.BuildEndereco(inf.emit?.enderNac), warnings, "Endereço Prestador", "infNFSe.emit.enderNac"),
            ["{{PREST_MUNICIPIO}}"] = DanfeFallback.OrDash($"{inf.xLocEmi} - {inf.emit?.enderNac?.UF}", warnings, "Município/UF Prestador", "infNFSe.xLocEmi | infNFSe.emit.enderNac.UF"),
            ["{{PREST_CEP}}"] = DanfeFallback.OrDash(Helper.FormatCep(inf.emit?.enderNac?.CEP), warnings, "CEP Prestador", "infNFSe.emit.enderNac.CEP"),
            ["{{PREST_CODIGO_IBGE}}"] = DanfeFallback.OrDash(municipioEmitente != null && municipioEmitente.CodigoIbge > 0 ? municipioEmitente.CodigoIbge.ToString() : null),
            ["{{PREST_FONE}}"] = DanfeFallback.OrDash(Helper.FormatTelefone(infDps.prest?.fone), warnings, "Fone Prestador", "infNFSe.DPS.InfDPS.prest.fone"),
            ["{{PREST_EMAIL}}"] = DanfeFallback.OrDash(infDps.prest?.email, warnings, "Email Prestador", "infNFSe.DPS.InfDPS.prest.email"),
            ["{{PREST_SIMPLES}}"] = GetDescricaoPrestadorSimples(infDps.prest?.regTrib?.opSimpNac),
            ["{{PREST_REGIME_SN}}"] = GetDescricaoRegimeSimples(infDps.prest?.regTrib?.regApTribSN),
            ["{{PREST_FANTASIA}}"] = DanfeFallback.OrDash(inf.emit?.xFant),
            ["{{PREST_CIDADE}}"] = DanfeFallback.OrDash(municipioEmitente?.Nome ?? inf.xLocEmi),
            ["{{PREST_UF_NOME}}"] = DanfeFallback.OrDash(municipioEmitente?.UfNome ?? inf.emit?.enderNac?.UF),
            ["{{PREST_UF}}"] = DanfeFallback.OrDash(municipioEmitente?.UfNome ?? inf.emit?.enderNac?.UF),
            ["{{PREST_PAIS}}"] = "Brasil",
            ["{{PREST_REGIME_ESP}}"] = GetDescricaoRegimeEspecial(infDps.prest?.regTrib?.regEspTrib),

            // Cabeçalho (danfe-nota-control.html): título/informações do município emissor,
            // cadastrados no municipios.csv. Sem cadastro, ficam em branco.
            ["{{PREFEITURA_TITULO}}"] = DanfeFallback.OrDash(municipioEmitente?.PrefeituraTitulo),
            ["{{PREFEITURA_INFO}}"] = DanfeFallback.OrDash(municipioEmitente?.PrefeituraInfo),

            // URL de consulta exibida no banner: sempre a URL do Nota Control (ISSNet) do
            // município emissor, nunca a URL de consulta pública nacional (que já aparece
            // separadamente nas Informações Complementares).
            ["{{QRCODE_URL}}"] = DanfeFallback.OrDash(municipioEmitente?.NotaControlUrl),

            // Rodapé do sistema (danfe-nota-control.html): só é exibido quando o nome e a
            // URL do sistema forem informados em DanfeOptions.SistemaNome/SistemaUrl.
            ["{{RODAPE_SISTEMA}}"] = BuildRodapeSistema(),

            // Intermediário é incluso condicionalmente mais abaixo

            // Tomador é incluso condicionalmente mais abaixo

            // Serviço
            ["{{SERV_CTRIBNAC}}"] = DanfeFallback.OrDash(descricaoTributoNacional, warnings, "Descrição Tributo Nacional", "infNFSe.DPS.InfDPS.serv.cServ.cTribNac | infNFSe.xTribNac").Limit(80),
            ["{{SERV_CTRIBNAC_COD}}"] = DanfeFallback.OrDash(cTribNacFormatado, warnings, "Código Tributo Nacional", "infNFSe.DPS.InfDPS.serv.cServ.cTribNac"),
            ["{{SERV_CTRIBNAC_CODIGO}}"] = DanfeFallback.OrDash(cTribNacFormatado, warnings, "Código Tributo Nacional", "infNFSe.DPS.InfDPS.serv.cServ.cTribNac"),
            ["{{SERV_CTRIBMUN}}"] = DanfeFallback.OrDash(descricaoTributoMunicipal, warnings, "Descrição Tributo Municipal", "infNFSe.DPS.InfDPS.serv.cServ.cTribMun | infNFSe.xTribMun").Limit(80),
            // Usado apenas pelo danfe-v2.html: código nacional/municipal combinado em um só
            // campo (só os códigos, sem descrição), no mesmo formato do DANFSe do portal
            // nacional (ex.: "08.02.01 / -").
            ["{{SERV_CTRIBNAC_MUN}}"] = $"{cTribNacFormatado} / {(string.IsNullOrWhiteSpace(cTribMun) ? "-" : cTribMun)}",
            // Usado apenas pelo danfe-v2.html: texto descritivo da tributação nacional
            // (infNFSe.xTribNac), exibido sem rótulo logo abaixo dos códigos, como no DANFSe
            // do portal nacional.
            ["{{SERV_XTRIBNAC}}"] = DanfeFallback.OrDash(xTribNac),
            // xTribMun já vem com o código do tributo municipal embutido no texto (ex.: "01.07 - Suporte técnico...");
            // ao contrário de descricaoTributoMunicipal, não reprefixa com cTribMun para evitar duplicar o código.
            ["{{SERV_ATIV_MUN}}"] = DanfeFallback.OrDash(xTribMun, warnings, "Atividade Municipal", "infNFSe.xTribMun").Limit(80),
            ["{{SERV_ATIVIDADE_MUNICIPAL}}"] = DanfeFallback.OrDash(xTribMun, warnings, "Atividade Municipal", "infNFSe.xTribMun").Limit(80),
            ["{{SERV_NBS}}"] = DanfeFallback.OrDash(infDps.serv?.cServ?.cNBS.ToString(), warnings, "cNBS", "infNFSe.DPS.InfDPS.serv.cServ.cNBS"),
            ["{{SERV_NBS_FMT}}"] = Helper.FormatNbs(infDps.serv?.cServ?.cNBS.ToString()),
            ["{{SERV_DESC_HTML}}"] = Helper.BuildDescricaoServicoHtml(infDps.serv?.cServ?.xDescServ),
            ["{{SERV_LOCAL}}"] = DanfeFallback.OrDash(municipioPrestador?.NomeComUf, warnings, "Município Prestação", "MunicipiosIbge.GetMunicipio(cLocPrestacao).NomeComUf"),
            ["{{SERV_PAIS}}"] = DanfeFallback.OrDash(infDps.serv?.locPrest?.cPaisPrestacao, warnings, "País da Prestação", "infNFSe.DPS.InfDPS.serv.locPrest.cPaisPrestacao"),
            ["{{SERV_PAIS_RESULTADO}}"] = DanfeFallback.OrDash(infDps.toma?.end?.endExt?.cPais, warnings, "País Resultado da Prestação do Serviço", "infNFSe.DPS.InfDPS.toma.end.endExt.cPais"),

            // Tributação Municipal
            ["{{ISS_TRIBUTACAO}}"] = GetDescricaoTributacao(infDps.valores?.trib?.tribMun?.tribISSQN),
            //TO DO: verificar se esse pais é o de prestação ou do tomador
            ["{{ISS_PAIS}}"] = DanfeFallback.OrDash(infDps.toma?.end?.endExt?.cPais, warnings, "País Resultado da Prestação do Serviço", "infNFSe.DPS.InfDPS.toma.end.endExt.cPais"),
            ["{{ISS_MUN_INC}}"] = DanfeFallback.OrDash(municpioISSQN?.NomeComUf, warnings, "Município Incidência", "MunicipiosIbge.GetMunicipio(cLocIncid).NomeComUf"),
            ["{{ISS_REGIME}}"] = GetDescricaoRegimeEspecial(infDps.prest?.regTrib?.regEspTrib),
            ["{{ISS_OPERACAO}}"] = GetDescricaoTipoImunidade(infDps.valores?.trib?.tribMun?.tpImunidade),
            ["{{ISS_SUSPENSAO}}"] = GetDescricaoTipoSuspensaoISSQN(infDps.valores?.trib?.tribMun?.exigSusp?.tpSusp),
            ["{{ISS_PROCESSO}}"] = DanfeFallback.OrDash(infDps.valores?.trib?.tribMun?.exigSusp?.nProcesso, warnings, "Número Processo Suspensão", "infNFSe.DPS.InfDPS.valores.trib.tribMun.exigSusp.nProcesso"),
            ["{{ISS_BENEFICIO}}"] = DanfeFallback.OrDash(infDps.valores?.trib?.tribMun?.BM?.nBM.ToString(), warnings, "Benefício Municipal", "infNFSe.DPS.InfDPS.valores.trib.tribMun.BM.nBM"),
            ["{{ISS_DESC_INCOND}}"] = DanfeFallback.OrCurrency(infDps.valores?.vDescCondIncond?.vDescIncond, ptBR, warnings, "vDescIncond", "infNFSe.valores.vDescCondIncond.vDescIncond"),
            ["{{ISS_DEDUCOES}}"] = DanfeFallback.OrCurrency(inf.valores?.vCalcDR, ptBR, warnings, "vCalcDR", "nfse.infNFSe.valores.vCalcDR"),
            ["{{ISS_CALCULO}}"] = DanfeFallback.OrCurrency(inf.valores?.vCalcBM, ptBR, warnings, "vCalcBM", "nfse.infNFSe.valores.vCalcBM"),
            ["{{ISS_BC}}"] = DanfeFallback.OrCurrency(inf.valores?.vBC, ptBR, warnings, "vBC", "nfse.infNFSe.valores.vBC"),
            ["{{ISS_ALIQ}}"] = DanfeFallback.OrPercent(vAliqAplic, ptBR, warnings, "pAliqAplic", "infNFSe.valores.pAliqAplic"),
            ["{{ISS_RETENCAO}}"] = GetDescricaoRetencao(tpRetIssqn),
            ["{{ISS_APURADO}}"] = DanfeFallback.OrCurrency(vIssqn, ptBR, warnings, "vISSQN", "infNFSe.valores.vISSQN"),

            // Tributação Federal
            ["{{FED_IRRF}}"] = DanfeFallback.OrCurrency(vIRRF, ptBR, warnings, "vIRRF", "infDps.valores.trib.tribFed.vRetIRRF"),
            ["{{FED_PIS}}"] = DanfeFallback.OrCurrency(vPIS, ptBR, warnings, "vPIS", "infNFSe.valores.trib.tribFed.piscofins.vPis"),
            ["{{FED_COFINS}}"] = DanfeFallback.OrCurrency(vCOFINS, ptBR, warnings, "vCOFINS", "infDps.valores.trib.tribFed.piscofins.vCofins"),
            ["{{FED_CSLL}}"] = DanfeFallback.OrCurrency(vCSLL, ptBR, warnings, "vCSLL", "infDps.valores.trib.tribFed.vRetCSLL"),
            ["{{FED_CP}}"] = DanfeFallback.OrCurrency(vCP, ptBR, warnings, "vCP", "infDps.valores.trib.tribFed.vRetCP"),
            ["{{FED_RET_PISCOFINSCSLL}}"] = GetDescricaoTipoRetencaoPisCofins(infDps.valores?.trib?.tribFed?.piscofins?.tpRetPisCofins),
            ["{{FED_RET_PISCOFINSCSLL_SEM_PREFIXO}}"] = GetDescricaoTipoRetencaoPisCofins(infDps.valores?.trib?.tribFed?.piscofins?.tpRetPisCofins, comPrefixo: false),
            ["{{FED_CST}}"] = GetDescricaoCSTFederal(infDps.valores?.trib?.tribFed?.piscofins?.CST),
            //["{{FED_TOTAL}}"] = DanfeFallback.OrCurrency(vTotTribFed, ptBR, warnings, "vTotTribFed", "infDps.valores.trib.totTrib.vTotTrib.vTotTribFed"), //não existe mais no layout novo

            // Valores
            ["{{VALOR_SERVICO}}"] = vServico.ToString("C", ptBR),
            ["{{VALOR_LIQUIDO}}"] = DanfeFallback.OrCurrency(vLiq, ptBR, warnings, "vLiq", "infNFSe.valores.vLiq"),
            ["{{DESC_COND}}"] = vDescCond != 0 ? vDescCond.ToString("C", ptBR) : "-",
            ["{{DESC_INCOND}}"] = vDescIncond != 0 ? vDescIncond.ToString("C", ptBR) : "-",
            ["{{ISS_RETIDO}}"] = (tpRetIssqn == 2) ? DanfeFallback.OrCurrency(vIssqn, ptBR, warnings, "vISSQN", "infNFSe.valores.vISSQN") : "-",
            ["{{FED_RETIDOS}}"] = vTotalRetFed == 0M ? "-" : vTotalRetFed.ToString("C", ptBR),
            ["{{PISCOFINS_DEB}}"] = vDebPisCofins != 0 ? vDebPisCofins.ToString("C", ptBR) : "-",

            // Totais tributos é inserido condicionalmente mais abaixo

            // Inf complementares
            ["{{INF_COMPLEMENTARES}}"] = PrependLinkConsultaNacional(linkConsultaNacional, Helper.BuildInfComplementares(infDps.serv, infDps.subst)),
            ["{{INF_COMPLEMENTARES_CTRL}}"] = PrependLinkConsultaNacional(linkConsultaNacional, Helper.BuildInfComplementaresControl(inf.xOutInf, infDps.serv, infDps.subst)),
            ["{{INF_COMPLEMENTARES_NOTACONTROL}}"] = AppendLinkConsultaNacionalVermelho(linkConsultaNacional, Helper.BuildInfComplementaresControl(inf.xOutInf, infDps.serv, infDps.subst)),
            // Usado apenas pelo danfe-v2.html: informações complementares incluindo
            // infNFSe.xOutInf e os totais aproximados dos tributos (Lei nº 12.741/2012), mas
            // sem o link de consulta pública nacional (a pedido, para não duplicar informação
            // já presente em outro ponto do leiaute v2.0).
            ["{{INF_COMPLEMENTARES_V2}}"] = infComplementaresV2
        };
        // Tomador (condicional)
        foreach (var kv in BuildTomadorMap(infDps, warnings))
            map[kv.Key] = kv.Value;

        // Intermediário (condicional)
        foreach (var kv in BuildIntermediarioMap(infDps, warnings))
            map[kv.Key] = kv.Value;

        // Destinatário (condicional)
        foreach (var kv in BuildDestinatarioMap(infDps, warnings))
            map[kv.Key] = kv.Value;

        // Totais tributos (já calculados acima, antes do mapa principal)
        foreach (var kv in totaisTributosMap)
            map[kv.Key] = kv.Value;

        // IBS/CBS (reforma tributária)
        foreach (var kv in BuildIbsCbsMap(inf, infDps, ptBR, warnings))
            map[kv.Key] = kv.Value;

        // Pré-visualização: número e data/hora da NFS-e só existem depois da emissão.
        if (isPreview)
        {
            map["{{NUMERO_NFSE}}"] = "-";
            map["{{DATA_HORA_EMISSAO}}"] = "-";
        }

        template = Helper.ApplyConditionalSections(template, hasTomador, hasIntermediario, hasDestinatario, hasLogoEmpresa, isDestinatarioProprioTomador);

        // A legenda do QR Code é fixa no template e falaria de uma chave que ainda não existe.
        if (isPreview)
        {
            template = Regex.Replace(template, @"(<div class=""qr-caption"">)[\s\S]*?(</div>)",
                "$1Pré-visualização: o QR Code e a chave de acesso só existem depois da emissão da NFS-e.$2");
        }

        // Aplica os replaces
        foreach (var kv in map)
        {
            bool isRawHtml =
                kv.Key == "{{SERV_DESC_HTML}}" ||
                kv.Key == "{{INF_COMPLEMENTARES}}" ||
                kv.Key == "{{INF_COMPLEMENTARES_CTRL}}" ||
                kv.Key == "{{INF_COMPLEMENTARES_NOTACONTROL}}" ||
                kv.Key == "{{INF_COMPLEMENTARES_V2}}" ||
                kv.Key == "{{LOGO_NAME}}" ||
                kv.Key == "{{PREFEITURA_INFO}}" ||
                kv.Key == "{{RODAPE_SISTEMA}}" ||
                kv.Key == "{{NFSE_CANCELADA_DIV}}" ||
                kv.Key == "{{NFSE_SUBSTITUIDA_DIV}}";

            string value = isRawHtml ? kv.Value : Helper.HtmlEncode(kv.Value);
            template = template.Replace(kv.Key, value ?? string.Empty);
        }

        // Detecta placeholders não resolvidos (opcional, mas recomendado)
        foreach (var placeholder in map.Keys)
        {
            if (template.Contains(placeholder))
            {
                warnings.TemplatePlaceholderEmpty(placeholder);
                template = template.Replace(placeholder, string.Empty);
            }
        }

        return (template, warnings.Warnings);
    }

    // Prefixa o link de consulta pública nacional (mesma URL usada no QR code) às
    // informações complementares, em ambos os templates.
    // Rodapé de marca do sistema (danfe-nota-control.html): só monta o HTML (div incluída)
    // quando nome e URL estiverem ambos configurados em DanfeOptions; caso contrário fica
    // vazio, sem deixar nenhum espaço/borda residual no template.
    private string BuildRodapeSistema()
    {
        if (string.IsNullOrWhiteSpace(_options.SistemaNome) || string.IsNullOrWhiteSpace(_options.SistemaUrl))
            return string.Empty;

        var nome = Helper.HtmlEncode(_options.SistemaNome!);
        var url = Helper.HtmlEncode(_options.SistemaUrl!);
        return $"<div class=\"rodape-marca\">{nome} &bull; <a href=\"{url}\">{url}</a></div>";
    }

    private static string PrependLinkConsultaNacional(string link, string resto)
    {
        return string.IsNullOrWhiteSpace(resto) || resto == "-" ? link : $"{link}<br/>{resto}";
    }

    // Usado apenas pelo template danfe-nota-control.html: o link de consulta nacional vai
    // ao final das informações complementares, destacado em vermelho (mesma cor de
    // "VALIDADE_JURIDICA" no cabeçalho).
    private static string AppendLinkConsultaNacionalVermelho(string link, string resto)
    {
        var linkVermelho = $"<span style=\"color:#c00000; font-weight:bold;\">{link}</span>";
        // Linha em branco (<br/><br/>) separando o texto das informações complementares do link.
        return string.IsNullOrWhiteSpace(resto) || resto == "-" ? linkVermelho : $"{resto}<br/><br/>{linkVermelho}";
    }

    private string? GetLogoMunicipio(MunicipiosIbge.Municipio? municipio)
    {
        var imageCodigoIbge = Path.Combine(_basePath, "assets", "logos", $"{municipio?.CodigoIbge}.png");
        if (File.Exists(imageCodigoIbge))
            return Helper.GetLogo(imageCodigoIbge);

        return Helper.GetLogo(Path.Combine(_basePath, municipio?.LogoPath ?? string.Empty));
    }
    private Dictionary<string, string> BuildTomadorMap(InfDPS infDps, DanfeWarningCollector warnings)
    {
        if (infDps.toma == null)
            return new Dictionary<string, string>();

        int? tomaCMun = infDps.toma.end?.endNac?.cMun;
        var tomaMun = tomaCMun.HasValue ? MunicipiosIbge.GetMunicipio(tomaCMun) : null;

        return new Dictionary<string, string>
        {
            ["{{TOMA_CNPJ}}"] =
                !string.IsNullOrEmpty(infDps.toma.CPF)
                    ? DanfeFallback.OrDash(
                        Helper.FormatCpf(infDps.toma.CPF),
                        warnings,
                        "CNPJ Tomador",
                        "infNFSe.DPS.InfDPS.toma.CPF")
                    : DanfeFallback.OrDash(
                        Helper.FormatCnpj(infDps.toma.CNPJ),
                        warnings,
                        "CNPJ Tomador",
                        "infNFSe.DPS.InfDPS.toma.CNPJ"),

            ["{{TOMA_IM}}"] = DanfeFallback.OrDash(infDps.toma.IM),
            ["{{TOMA_RAZAO}}"] = DanfeFallback.OrDash(
                infDps.toma.xNome,
                warnings,
                "xNome Tomador",
                "infNFSe.DPS.InfDPS.toma.xNome"),

            ["{{TOMA_ENDERECO}}"] = DanfeFallback.OrDash(
                Helper.BuildEndereco(infDps.toma.end),
                warnings,
                "Endereço Tomador",
                "infNFSe.DPS.InfDPS.toma.end"),

            ["{{TOMA_CEP}}"] = DanfeFallback.OrDash(
                Helper.FormatCep(infDps.toma.end?.endNac?.CEP),
                warnings,
                "CEP Tomador",
                "infNFSe.DPS.InfDPS.toma.end.endNac.CEP"),

            ["{{TOMA_CODIGO_IBGE}}"] = DanfeFallback.OrDash(tomaMun != null && tomaMun.CodigoIbge > 0 ? tomaMun.CodigoIbge.ToString() : null),

            ["{{TOMA_CMUN}}"] = ResolveMunicipioNomeComUf(
                infDps.toma.end?.endNac?.cMun,
                warnings,
                "infNFSe.DPS.InfDPS.toma.end.endNac.cMun"),

            ["{{TOMA_EMAIL}}"] = DanfeFallback.OrDash(
                infDps.toma.email,
                warnings,
                "Email Tomador",
                "infNFSe.DPS.InfDPS.toma.email"),

            ["{{TOMA_FONE}}"] = DanfeFallback.OrDash(
                Helper.FormatTelefone(infDps.toma.fone),
                warnings,
                "Fone Tomador",
                "infNFSe.DPS.InfDPS.toma.fone"),

            ["{{TOMA_CIDADE}}"] = DanfeFallback.OrDash(tomaMun?.Nome),
            ["{{TOMA_UF_NOME}}"] = DanfeFallback.OrDash(tomaMun?.UfNome),
            ["{{TOMA_UF}}"] = DanfeFallback.OrDash(tomaMun?.UfNome),
            ["{{TOMA_PAIS}}"] = infDps.toma.end?.endExt != null
                ? DanfeFallback.OrDash(infDps.toma.end.endExt.cPais)
                : "Brasil",

            // Tomador não tem Nome Fantasia no schema nacional; mantido "-" para o template
            // que exibe esse campo (não há dado equivalente a exibir).
            ["{{TOMA_FANTASIA}}"] = "-"
        };
    }
    private Dictionary<string, string> BuildIntermediarioMap(InfDPS infDps, DanfeWarningCollector warnings)
    {
        if (infDps.interm == null)
            return new Dictionary<string, string>();

        int? interCMun = infDps.interm.end?.endNac?.cMun;
        var interMun = interCMun.HasValue ? MunicipiosIbge.GetMunicipio(interCMun) : null;

        return new Dictionary<string, string>
        {
            ["{{INTER_CNPJ}}"] =
                !string.IsNullOrEmpty(infDps.interm.CPF)
                    ? DanfeFallback.OrDash(
                        Helper.FormatCpf(infDps.interm.CPF),
                        warnings,
                        "CNPJ Intermediário",
                        "infNFSe.DPS.InfDPS.interm.CPF")
                    : DanfeFallback.OrDash(
                        Helper.FormatCnpj(infDps.interm.CNPJ),
                        warnings,
                        "CNPJ Intermediário",
                        "infNFSe.DPS.InfDPS.interm.CNPJ"),

            ["{{INTER_IM}}"] = DanfeFallback.OrDash(infDps.interm.IM),

            ["{{INTER_RAZAO}}"] = DanfeFallback.OrDash(
                infDps.interm.xNome,
                warnings,
                "xNome Intermediário",
                "infNFSe.DPS.InfDPS.interm.xNome"),

            ["{{INTER_ENDERECO}}"] = DanfeFallback.OrDash(
                Helper.BuildEndereco(infDps.interm.end),
                warnings,
                "Endereço Intermediário",
                "infNFSe.DPS.InfDPS.interm.end"),

            ["{{INTER_CEP}}"] = DanfeFallback.OrDash(
                Helper.FormatCep(infDps.interm.end?.endNac?.CEP),
                warnings,
                "CEP Intermediário",
                "infNFSe.DPS.InfDPS.interm.end.endNac.CEP"),

            ["{{INTER_CODIGO_IBGE}}"] = DanfeFallback.OrDash(interMun != null && interMun.CodigoIbge > 0 ? interMun.CodigoIbge.ToString() : null),

            ["{{INTER_CMUN}}"] = ResolveMunicipioNomeComUf(
                infDps.interm.end?.endNac?.cMun,
                warnings,
                "infNFSe.DPS.InfDPS.interm.end.endNac.cMun"),

            ["{{INTER_EMAIL}}"] = DanfeFallback.OrDash(
                infDps.interm.email,
                warnings,
                "Email Intermediário",
                "infNFSe.DPS.InfDPS.interm.email"),

            ["{{INTER_FONE}}"] = DanfeFallback.OrDash(
                Helper.FormatTelefone(infDps.interm.fone),
                warnings,
                "Fone Intermediário",
                "infNFSe.DPS.InfDPS.interm.fone"),

            ["{{INTER_CIDADE}}"] = DanfeFallback.OrDash(interMun?.Nome),
            ["{{INTER_UF}}"] = DanfeFallback.OrDash(interMun?.UfNome),
            ["{{INTER_PAIS}}"] = infDps.interm.end?.endExt != null
                ? DanfeFallback.OrDash(infDps.interm.end.endExt.cPais)
                : "Brasil"
        };
    }

    private Dictionary<string, string> BuildDestinatarioMap(InfDPS infDps, DanfeWarningCollector warnings)
    {
        var dest = infDps.IBSCBS?.dest;
        if (dest == null)
            return new Dictionary<string, string>();

        int? destCMun = dest.end?.endNac?.cMun;
        var destMun = destCMun.HasValue ? MunicipiosIbge.GetMunicipio(destCMun) : null;

        return new Dictionary<string, string>
        {
            ["{{DEST_CNPJ}}"] =
                !string.IsNullOrEmpty(dest.CPF)
                    ? DanfeFallback.OrDash(
                        Helper.FormatCpf(dest.CPF),
                        warnings,
                        "CNPJ Destinatário",
                        "infNFSe.DPS.InfDPS.IBSCBS.dest.CPF")
                    : DanfeFallback.OrDash(
                        Helper.FormatCnpj(dest.CNPJ),
                        warnings,
                        "CNPJ Destinatário",
                        "infNFSe.DPS.InfDPS.IBSCBS.dest.CNPJ"),

            ["{{DEST_RAZAO}}"] = DanfeFallback.OrDash(
                dest.xNome,
                warnings,
                "xNome Destinatário",
                "infNFSe.DPS.InfDPS.IBSCBS.dest.xNome"),

            ["{{DEST_ENDERECO}}"] = DanfeFallback.OrDash(
                Helper.BuildEndereco(dest.end),
                warnings,
                "Endereço Destinatário",
                "infNFSe.DPS.InfDPS.IBSCBS.dest.end"),

            ["{{DEST_CEP}}"] = DanfeFallback.OrDash(
                Helper.FormatCep(dest.end?.CEP),
                warnings,
                "CEP Destinatário",
                "infNFSe.DPS.InfDPS.IBSCBS.dest.end.CEP"),

            ["{{DEST_CODIGO_IBGE}}"] = DanfeFallback.OrDash(destMun != null && destMun.CodigoIbge > 0 ? destMun.CodigoIbge.ToString() : null),

            ["{{DEST_CMUN}}"] = ResolveMunicipioNomeComUf(
                dest.end?.endNac?.cMun,
                warnings,
                "infNFSe.DPS.InfDPS.IBSCBS.dest.end.endNac.cMun"),

            ["{{DEST_EMAIL}}"] = DanfeFallback.OrDash(
                dest.email,
                warnings,
                "Email Destinatário",
                "infNFSe.DPS.InfDPS.IBSCBS.dest.email"),

            ["{{DEST_FONE}}"] = DanfeFallback.OrDash(
                Helper.FormatTelefone(dest.fone),
                warnings,
                "Fone Destinatário",
                "infNFSe.DPS.InfDPS.IBSCBS.dest.fone"),

            ["{{DEST_CIDADE}}"] = DanfeFallback.OrDash(destMun?.Nome),
            ["{{DEST_UF}}"] = DanfeFallback.OrDash(destMun?.UfNome),
            ["{{DEST_PAIS}}"] = dest.end?.endExt != null
                ? DanfeFallback.OrDash(dest.end.endExt.cPais)
                : "Brasil"
        };
    }

    private Dictionary<string, string> BuildTotaisTributosMap(InfDPS infDps, CultureInfo ptBR, DanfeWarningCollector warnings)
    {
        if (infDps.valores?.trib?.totTrib?.pTotTribSN != null && infDps.valores?.trib?.totTrib?.pTotTribSN != 0)
            return new Dictionary<string, string>
            {
                // Totais tributos (Simples Nacional)
                ["{{TOT_FED}}"] = "-",
                ["{{TOT_EST}}"] = "-",
                ["{{TOT_MUN}}"] = "-"
            };

        if (infDps.valores?.trib?.totTrib?.pTotTrib?.pTotTribFed != null)
            return new Dictionary<string, string>
            {
                // Totais tributos (percentual)
                ["{{TOT_FED}}"] = DanfeFallback.OrPercent(infDps.valores?.trib?.totTrib?.pTotTrib?.pTotTribFed, ptBR, warnings, "pTotTribFed", "infDps.valores.trib.totTrib.pTotTrib.pTotTribFed"),
                ["{{TOT_EST}}"] = DanfeFallback.OrPercent(infDps.valores?.trib?.totTrib?.pTotTrib?.pTotTribEst, ptBR, warnings, "pTotTribEst", "infDps.valores.trib.totTrib.pTotTrib.pTotTribEst"),
                ["{{TOT_MUN}}"] = DanfeFallback.OrPercent(infDps.valores?.trib?.totTrib?.pTotTrib?.pTotTribMun, ptBR, warnings, "pTotTribMun", "infDps.valores.trib.totTrib.pTotTrib.pTotTribMun"),
            };

        return new Dictionary<string, string>
        {
            // Totais tributos (valores)
            ["{{TOT_FED}}"] = DanfeFallback.OrCurrency(infDps.valores?.trib?.totTrib?.vTotTrib?.vTotTribFed, ptBR, warnings, "vTotTribFed", "infDps.valores.trib.totTrib.vTotTrib.vTotTribFed"),
            ["{{TOT_EST}}"] = DanfeFallback.OrCurrency(infDps.valores?.trib?.totTrib?.vTotTrib?.vTotTribEst, ptBR, warnings, "vTotTribEst", "infDps.valores.trib.totTrib.vTotTrib.vTotTribEst"),
            ["{{TOT_MUN}}"] = DanfeFallback.OrCurrency(infDps.valores?.trib?.totTrib?.vTotTrib?.vTotTribMun, ptBR, warnings, "vTotTribMun", "infDps.valores.trib.totTrib.vTotTrib.vTotTribMun"),
        };
    }

    // Bloco IBS/CBS (reforma tributária). Combina os indicadores/classificação do
    // infNFSe.DPS.InfDPS.IBSCBS (nível DPS) com os totalizadores/alíquotas do
    // infNFSe.IBSCBS (nível NFSe) -- dois elementos <IBSCBS> distintos no XML nacional.
    private Dictionary<string, string> BuildIbsCbsMap(InfNFSe inf, InfDPS infDps, CultureInfo ptBR, DanfeWarningCollector warnings)
    {
        var dpsIbs = infDps.IBSCBS;
        var nfseIbs = inf.IBSCBS;
        var gIbsCbs = dpsIbs?.valores?.trib?.gIBSCBS;
        var gTribRegular = gIbsCbs?.gTribRegular;

        MunicipiosIbge.Municipio? municipioIncidIbs = null;
        if (int.TryParse(nfseIbs?.cLocalidadeIncid, out var cLocIncidIbs))
            municipioIncidIbs = MunicipiosIbge.GetMunicipio(cLocIncidIbs);

        var codIndOp = DanfeFallback.OrDash(dpsIbs?.cIndOp);
        var classTrib = DanfeFallback.OrDash(gIbsCbs?.cClassTrib);
        var cstCodigo = DanfeFallback.OrDash(gIbsCbs?.CST);
        var sitTrib = GetDescricaoCSTIBSCBS(gIbsCbs?.CST);
        var codIbgeIncid = DanfeFallback.OrDash(nfseIbs?.cLocalidadeIncid);
        var munIncid = DanfeFallback.OrDash(municipioIncidIbs?.NomeComUf ?? nfseIbs?.xLocalidadeIncid);
        var tipoOperacao = DanfeFallback.OrDash(dpsIbs?.tpOper);
        var enteGov = DanfeFallback.OrDash(dpsIbs?.tpEnteGov);
        var vBC = DanfeFallback.OrCurrency(nfseIbs?.valores?.vBC, ptBR, warnings, "vBC", "infNFSe.IBSCBS.valores.vBC");

        var cbsAliq = DanfeFallback.OrPercent(nfseIbs?.valores?.fed?.pCBS, ptBR, warnings, "pCBS", "infNFSe.IBSCBS.valores.fed.pCBS");
        var cbsRed = DanfeFallback.OrPercent(nfseIbs?.valores?.fed?.pRedAliqCBS, ptBR, warnings, "pRedAliqCBS", "infNFSe.IBSCBS.valores.fed.pRedAliqCBS");
        var cbsAliqEfet = DanfeFallback.OrPercent(nfseIbs?.valores?.fed?.pAliqEfetCBS, ptBR, warnings, "pAliqEfetCBS", "infNFSe.IBSCBS.valores.fed.pAliqEfetCBS");
        var cbsValor = DanfeFallback.OrCurrency(nfseIbs?.totCIBS?.gCBS?.vCBS, ptBR, warnings, "vCBS", "infNFSe.IBSCBS.totCIBS.gCBS.vCBS");

        var ufAliq = DanfeFallback.OrPercent(nfseIbs?.valores?.uf?.pIBSUF, ptBR, warnings, "pIBSUF", "infNFSe.IBSCBS.valores.uf.pIBSUF");
        var ufRed = DanfeFallback.OrPercent(nfseIbs?.valores?.uf?.pRedAliqUF, ptBR, warnings, "pRedAliqUF", "infNFSe.IBSCBS.valores.uf.pRedAliqUF");
        var ufAliqEfet = DanfeFallback.OrPercent(nfseIbs?.valores?.uf?.pAliqEfetUF, ptBR, warnings, "pAliqEfetUF", "infNFSe.IBSCBS.valores.uf.pAliqEfetUF");
        var ufValor = DanfeFallback.OrCurrency(nfseIbs?.totCIBS?.gIBS?.gIBSUFTot?.vIBSUF, ptBR, warnings, "vIBSUF", "infNFSe.IBSCBS.totCIBS.gIBS.gIBSUFTot.vIBSUF");

        var munAliq = DanfeFallback.OrPercent(nfseIbs?.valores?.mun?.pIBSMun, ptBR, warnings, "pIBSMun", "infNFSe.IBSCBS.valores.mun.pIBSMun");
        var munRed = DanfeFallback.OrPercent(nfseIbs?.valores?.mun?.pRedAliqMun, ptBR, warnings, "pRedAliqMun", "infNFSe.IBSCBS.valores.mun.pRedAliqMun");
        var munAliqEfet = DanfeFallback.OrPercent(nfseIbs?.valores?.mun?.pAliqEfetMun, ptBR, warnings, "pAliqEfetMun", "infNFSe.IBSCBS.valores.mun.pAliqEfetMun");
        var munValor = DanfeFallback.OrCurrency(nfseIbs?.totCIBS?.gIBS?.gIBSMunTot?.vIBSMun, ptBR, warnings, "vIBSMun", "infNFSe.IBSCBS.totCIBS.gIBS.gIBSMunTot.vIBSMun");

        var codCredPres = DanfeFallback.OrDash(gIbsCbs?.cCredPres);
        var classTribReg = DanfeFallback.OrDash(gTribRegular?.cClassTribReg);
        var sitTribReg = gTribRegular == null ? "-" : GetDescricaoCSTIBSCBS(gTribRegular.CSTReg);

        var totRetencao = DanfeFallback.OrCurrency(inf.valores?.vTotalRet, ptBR, warnings, "vTotalRet", "infNFSe.valores.vTotalRet");
        var totCbs = DanfeFallback.OrCurrency(nfseIbs?.totCIBS?.gCBS?.vCBS, ptBR, warnings, "vCBS", "infNFSe.IBSCBS.totCIBS.gCBS.vCBS");
        var totIbs = DanfeFallback.OrCurrency(nfseIbs?.totCIBS?.gIBS?.vIBSTot, ptBR, warnings, "vIBSTot", "infNFSe.IBSCBS.totCIBS.gIBS.vIBSTot");
        var totLiquido = DanfeFallback.OrCurrency(inf.valores?.vLiq, ptBR, warnings, "vLiq", "infNFSe.valores.vLiq");
        var totNf = DanfeFallback.OrCurrency(nfseIbs?.totCIBS?.vTotNF, ptBR, warnings, "vTotNF", "infNFSe.IBSCBS.totCIBS.vTotNF");

        // Total do IBS/CBS: soma dos totalizadores de IBS e CBS (sem tag própria no XML —
        // vTotNF já é o total final da NFS-e, incluindo o valor da operação).
        decimal vTotalIbsCbs = (nfseIbs?.totCIBS?.gIBS?.vIBSTot ?? 0M) + (nfseIbs?.totCIBS?.gCBS?.vCBS ?? 0M);
        var totIbsCbs = vTotalIbsCbs.ToString("C", ptBR);

        return new Dictionary<string, string>
        {
            ["{{IBS_COD_IND_OP}}"] = codIndOp,
            ["{{IBSCBS_CINDOP}}"] = codIndOp,
            ["{{IBS_CLASS_TRIB}}"] = classTrib,
            ["{{IBSCBS_CCLASSTRIB}}"] = classTrib,
            ["{{IBS_CST}}"] = cstCodigo,
            ["{{IBSCBS_CST}}"] = cstCodigo,
            ["{{IBS_SIT_TRIB}}"] = sitTrib,
            ["{{IBSCBS_SITUACAO}}"] = sitTrib,
            ["{{IBS_COD_IBGE_INCID}}"] = codIbgeIncid,
            ["{{IBSCBS_COD_IBGE_INCID}}"] = codIbgeIncid,
            ["{{IBS_MUN_INCID}}"] = munIncid,
            ["{{IBSCBS_MUN_INCID}}"] = munIncid,
            ["{{IBS_TOTAL_IBSCBS}}"] = totIbsCbs,
            ["{{IBSCBS_TOTAL_IBSCBS}}"] = totIbsCbs,
            ["{{IBS_TIPO_OPERACAO}}"] = tipoOperacao,
            ["{{IBSCBS_TPOPER}}"] = tipoOperacao,
            ["{{IBS_ENTE_GOV}}"] = enteGov,
            ["{{IBSCBS_TPENTEGOV}}"] = enteGov,
            // Sem tag confirmada no XML/XSD atual para o percentual de redução de compra
            // governamental; fica fixo em "-" até termos a especificação oficial do campo.
            ["{{IBSCBS_PREDUTOR}}"] = "-",
            ["{{IBS_BC}}"] = vBC,
            ["{{IBSCBS_VBC}}"] = vBC,

            ["{{IBS_CBS_ALIQ}}"] = cbsAliq,
            ["{{IBSCBS_PCBS}}"] = cbsAliq,
            ["{{IBS_CBS_RED}}"] = cbsRed,
            ["{{IBSCBS_PREDALIQCBS}}"] = cbsRed,
            ["{{IBS_CBS_ALIQ_EFET}}"] = cbsAliqEfet,
            ["{{IBSCBS_PALIQEFETCBS}}"] = cbsAliqEfet,
            ["{{IBS_CBS_VALOR}}"] = cbsValor,
            ["{{IBSCBS_VCBS}}"] = cbsValor,

            ["{{IBS_UF_ALIQ}}"] = ufAliq,
            ["{{IBSCBS_PIBSUF}}"] = ufAliq,
            ["{{IBS_UF_RED}}"] = ufRed,
            ["{{IBSCBS_PREDALIQIBSUF}}"] = ufRed,
            ["{{IBS_UF_ALIQ_EFET}}"] = ufAliqEfet,
            ["{{IBSCBS_PALIQEFETIBSUF}}"] = ufAliqEfet,
            ["{{IBS_UF_VALOR}}"] = ufValor,
            ["{{IBSCBS_VIBSUF}}"] = ufValor,

            ["{{IBS_MUN_ALIQ}}"] = munAliq,
            ["{{IBSCBS_PIBSMUN}}"] = munAliq,
            ["{{IBS_MUN_RED}}"] = munRed,
            ["{{IBSCBS_PREDALIQIBSMUN}}"] = munRed,
            ["{{IBS_MUN_ALIQ_EFET}}"] = munAliqEfet,
            ["{{IBSCBS_PALIQEFETIBSMUN}}"] = munAliqEfet,
            ["{{IBS_MUN_VALOR}}"] = munValor,
            ["{{IBSCBS_VIBSMUN}}"] = munValor,

            ["{{IBS_COD_CRED_PRES}}"] = codCredPres,
            ["{{IBSCBS_CCREDPRES}}"] = codCredPres,
            // Percentuais/valores de crédito presumido: sem tag confirmada no XML/XSD atual.
            ["{{IBSCBS_PCREDPRESCBS}}"] = "-",
            ["{{IBSCBS_PCREDPRESIBS}}"] = "-",
            ["{{IBSCBS_VCREDPRESCBS}}"] = "-",
            ["{{IBSCBS_VCREDPRESIBS}}"] = "-",

            ["{{IBS_CLASS_TRIB_REG}}"] = classTribReg,
            ["{{IBSCBS_CCLASSTRIBREG}}"] = classTribReg,
            ["{{IBS_SIT_TRIB_REG}}"] = sitTribReg,
            ["{{IBSCBS_SITUACAOREG}}"] = sitTribReg,
            // Alíquotas/valores efetivos regulares: sem tag confirmada no XML/XSD atual
            // (só existiriam quando gTribRegular estiver presente, o que não ocorre nas
            // notas de referência analisadas até agora).
            ["{{IBSCBS_PALIQEFETREGCBS}}"] = "-",
            ["{{IBSCBS_PALIQEFETREGIBSUF}}"] = "-",
            ["{{IBSCBS_PALIQEFETREGIBSMUN}}"] = "-",
            ["{{IBSCBS_VTRIBREGCBS}}"] = "-",
            ["{{IBSCBS_VTRIBREGIBSUF}}"] = "-",
            ["{{IBSCBS_VTRIBREGIBSMUN}}"] = "-",

            ["{{IBS_TOT_RETENCAO}}"] = totRetencao,
            ["{{IBSCBS_TOTAL_RETENCAO}}"] = totRetencao,
            ["{{IBS_TOT_CBS}}"] = totCbs,
            ["{{IBSCBS_TOTAL_CBS}}"] = totCbs,
            ["{{IBS_TOT_IBS}}"] = totIbs,
            ["{{IBSCBS_TOTAL_IBS}}"] = totIbs,
            ["{{IBS_TOT_LIQUIDO}}"] = totLiquido,
            ["{{IBSCBS_TOTAL_LIQUIDO}}"] = totLiquido,
            ["{{IBS_TOT_NF}}"] = totNf,
            ["{{IBSCBS_TOTAL_NF}}"] = totNf,
        };
    }

    // Helper local: resolve município do tomador sem explodir e com warning
    private static string ResolveMunicipioNomeComUf(int? cMun, DanfeWarningCollector warnings, string path)
    {
        if (!cMun.HasValue)
        {
            warnings.FieldMissing("cMun", path, "-");
            return "-";
        }

        var mun = MunicipiosIbge.GetMunicipio(cMun.Value);
        if (mun == null)
        {
            warnings.MunicipioNotFound(path);
            return "-";
        }

        return DanfeFallback.OrDash(mun.NomeComUf, warnings, "NomeComUf", path);
    }

    private string GetDescricaoRetencao(int? tpRetISSQN)
    {
        switch (tpRetISSQN)
        {
            case 1:
                return "Não Retido";
            case 2:
                return "Retido pelo Tomador";
            case 3:
                return "Retido pelo Intermediario";
            default:
                return "-";
        }
    }

    internal static string GetDescricaoTipoRetencaoPisCofins(int? tpRetPisCofins, bool comPrefixo = true)
    {
        /*
           Tipo de retenção ao do PIS/COFINS:

            0 - PIS/COFINS/CSLL Não Retidos;
            1 - PIS/COFINS Retidos;
            2 - PIS/COFINS Não Retidos;
            3 - PIS/COFINS/CSLL Retidos;
            4 - PIS/COFINS Retidos, CSLL Não Retido;
            5 - PIS Retido, COFINS/CSLL Não Retidos;
            6 - COFINS Retido, PIS/CSLL Não Retidos;
            7 - PIS Não Retido, COFINS/CSLL Retidos;
            8 - PIS/COFINS Não Retidos, CSLL Retido;
            9 - COFINS Não Retido, PIS/CSLL Retidos;
         */
        string? descricao = tpRetPisCofins switch
        {
            0 => "PIS/COFINS/CSLL Não Retidos",
            1 => "PIS/COFINS Retidos",
            2 => "PIS/COFINS Não Retidos",
            3 => "PIS/COFINS/CSLL Retidos",
            4 => "PIS/COFINS Retidos, CSLL Não Retido",
            5 => "PIS Retido, COFINS/CSLL Não Retidos",
            6 => "COFINS Retido, PIS/CSLL Não Retidos",
            7 => "PIS Não Retido, COFINS/CSLL Retidos",
            8 => "PIS/COFINS Não Retidos, CSLL Retido",
            9 => "COFINS Não Retido, PIS/CSLL Retidos",
            _ => null
        };

        if (descricao == null) return "-";

        return comPrefixo ? $"{tpRetPisCofins} - {descricao}" : descricao;
    }

    private string GetDescricaoSerieDps(int serie)
    {
        // Tabela nacional da série da DPS. Valores confirmados comparando DANFSe reais:
        // série 1 = RPS (nota de Goiânia), série 9 = RTS (nota de Aparecida de Goiânia) —
        // ou seja, depende do número da série, não do município emissor.
        switch (serie)
        {
            case 1:
                return "RPS - Recibo Provisórios de Serviços";
            case 9:
                return "RTS - Recibo Temporário de Prestação de Serviço";
            default:
                return serie.ToString();
        }
    }

    private string GetDescricaoCSTFederal(string? cst)
    {
        // Tabela oficial do CST de PIS/COFINS. Códigos fora da tabela retornam o próprio
        // código em vez de arriscar um texto incorreto.
        if (string.IsNullOrWhiteSpace(cst)) return "-";
        switch (cst)
        {
            case "00":
                return "Nenhum";
            case "01":
                return "Operação Tributável com Alíquota Básica";
            case "02":
                return "Operação Tributável com Alíquota Diferenciada";
            case "03":
                return "Operação Tributável com Alíquota por Unidade de Medida de Produto";
            case "04":
                return "Operação Tributável monofásica - Revenda a Alíquota Zero";
            case "05":
                return "Operação Tributável por Substituição Tributária";
            case "06":
                return "Operação Tributável a Alíquota Zero";
            case "07":
                return "Operação Isenta da Contribuição";
            case "08":
                return "Operação sem Incidência da Contribuição";
            case "09":
                return "Operação com Suspensão da Contribuição";
            case "49":
                return "Outras Operações de Saída";
            case "50":
                return "Operação com Direito a Crédito - Vinculada Exclusivamente a Receita Tributada no Mercado Interno";
            case "51":
                return "Operação com Direito a Crédito - Vinculada Exclusivamente a Receita Não-Tributada no Mercado Interno";
            case "52":
                return "Operação com Direito a Crédito - Vinculada Exclusivamente a Receita de Exportação";
            case "53":
                return "Operação com Direito a Crédito - Vinculada a Receitas Tributadas e Não-Tributadas no Mercado Interno";
            case "54":
                return "Operação com Direito a Crédito - Vinculada a Receitas Tributadas no Mercado Interno e de Exportação";
            case "55":
                return "Operação com Direito a Crédito - Vinculada a Receitas Não Tributadas no Mercado Interno e de Exportação";
            case "56":
                return "Operação com Direito a Crédito - Vinculada a Receitas Tributadas e Não-Tributadas no Mercado Interno e de Exportação";
            case "60":
                return "Crédito Presumido - Operação de Aquisição Vinculada Exclusivamente a Receita Tributada no Mercado Interno";
            case "61":
                return "Crédito Presumido - Operação de Aquisição Vinculada Exclusivamente a Receita Não-Tributada no Mercado Interno";
            case "62":
                return "Crédito Presumido - Operação de Aquisição Vinculada Exclusivamente a Receita de Exportação";
            case "63":
                return "Crédito Presumido - Operação de Aquisição Vinculada a Receitas Tributadas e Não-Tributadas no Mercado Interno";
            case "64":
                return "Crédito Presumido - Operação de Aquisição Vinculada a Receitas Tributadas no Mercado Interno e de Exportação";
            case "65":
                return "Crédito Presumido - Operação de Aquisição Vinculada a Receitas Não-Tributadas no Mercado Interno e de Exportação";
            case "66":
                return "Crédito Presumido - Operação de Aquisição Vinculada a Receitas Tributadas e Não-Tributadas no Mercado Interno e de Exportação";
            case "67":
                return "Crédito Presumido - Outras Operações";
            case "70":
                return "Operação de Aquisição sem Direito a Crédito";
            case "71":
                return "Operação de Aquisição com Isenção";
            case "72":
                return "Operação de Aquisição com Suspensão";
            case "73":
                return "Operação de Aquisição a Alíquota Zero";
            case "74":
                return "Operação de Aquisição sem Incidência da Contribuição";
            case "75":
                return "Operação de Aquisição por Substituição Tributária";
            case "98":
                return "Outras Operações de Entrada";
            case "99":
                return "Outras Operações";
            default:
                return cst!;
        }
    }

    internal static string GetDescricaoCSTIBSCBS(string? cst)
    {
        // Tabela oficial do CST do IBS/CBS (reforma tributária). Códigos fora da tabela
        // retornam o próprio código em vez de arriscar um texto incorreto.
        if (string.IsNullOrWhiteSpace(cst)) return "-";
        switch (cst)
        {
            case "000":
                return "Tributação integral";
            case "010":
                return "Tributação com alíquotas uniformes";
            case "011":
                return "Tributação com alíquotas uniformes reduzidas";
            case "200":
                return "Alíquota reduzida";
            case "220":
                return "Alíquota fixa";
            case "221":
                return "Alíquota fixa proporcional";
            case "222":
                return "Redução de Base de Cálculo";
            case "400":
                return "Isenção";
            case "410":
                return "Imunidade e não incidência";
            case "510":
                return "Diferimento";
            case "515":
                return "Diferimento com redução de alíquota";
            case "550":
                return "Suspensão";
            case "620":
                return "Tributação Monofásica";
            case "800":
                return "Transferência de crédito";
            case "810":
                return "Ajuste de IBS na ZFM";
            case "811":
                return "Ajustes";
            case "820":
                return "Tributação em documento específico";
            case "830":
                return "Exclusão da Base de Cálculo";
            default:
                return cst!;
        }
    }

    private string GetDescricaoTributacao(int? tribISSQN)
    {
        switch (tribISSQN)
        {
            case 1:
                return "Operação Tributável";
            case 2:
                return "Imunidade";
            case 3:
                return "Exportação de serviço";
            case 4:
                return "Não Incidência";
            default:
                return "";
        }
    }

    // Usado pelo campo "Situação da NFS-e" (danfe-v2.html): reflete o mesmo status já
    // utilizado para as faixas diagonais de CANCELADA/SUBSTITUÍDA.
    private string GetDescricaoSituacaoNfse(DanfeStatus status)
    {
        switch (status)
        {
            case DanfeStatus.Cancelada:
                return "NFS-e Cancelada";
            case DanfeStatus.Substituida:
                return "NFS-e Substituída";
            case DanfeStatus.Previa:
                return "Pré-visualização (não emitida)";
            default:
                return "NFS-e Gerada";
        }
    }

    // Usado pelo campo "Finalidade" (danfe-v2.html), a partir de infNFSe.DPS.InfDPS.IBSCBS.finNFSe.
    private string GetDescricaoFinalidade(int? finNFSe)
    {
        switch (finNFSe)
        {
            case 0:
            case 1:
                return "NFS-e regular";
            case 2:
                return "NFS-e de ajuste";
            case 3:
                return "NFS-e de substituição";
            default:
                return "-";
        }
    }

    private string GetDescricaoEmitente(int tpEmis)
    {
        switch (tpEmis)
        {
            case 1:
                return "Prestador do Serviço";
            case 2:
                return "Tomador do Serviço";
            case 3:
                return "Intermediário";
            default:
                return "-";
        }
    }

    // Usado apenas pelo template danfe-nota-control.html: mesma informação de
    // GetDescricaoEmitente, mas na forma curta observada no leiaute de referência
    // (ex.: "Prestador" em vez de "Prestador do Serviço").
    private string GetDescricaoEmitenteCurto(int tpEmis)
    {
        switch (tpEmis)
        {
            case 1:
                return "Prestador";
            case 2:
                return "Tomador";
            case 3:
                return "Intermediário";
            default:
                return "-";
        }
    }

    private string GetDescricaoPrestadorSimples(int? opSimpNac)
    {
        switch (opSimpNac)
        {
            case 1:
                return "Não Optante";
            case 2:
                return "Optante - Microempreendedor Individual(MEI)";
            case 3:
                return "Optante - Microempresa ou Empresa de Pequeno Porte (ME/EPP)";
            default:
                return "-";
        }
    }
    private string GetDescricaoRegimeSimples(int? regApTribSN)
    {
        /*
          Opção para que o contribuinte optante pelo Simples Nacional ME/EPP (opSimpNac = 3) possa indicar, ao emitir o documento fiscal, em qual regime de apuração os tributos federais e municipal estão inseridos, caso tenha ultrapassado algum sublimite ou limite definido para o Simples Nacional.
            1 – Regime de apuração dos tributos federais e municipal pelo SN;
            2 – Regime de apuração dos tributos federais pelo SN e ISSQN  por fora do SN conforme respectiva legislação municipal do tributo;
            3 – Regime de apuração dos tributos federais e municipal por fora do SN conforme respectivas legilações federal e municipal de cada tributo;
         */
        switch (regApTribSN)
        {
            case 1:
                return "Regime de apuração dos tributos federais e municipal pelo Simples Nacional";
            case 2:
                return "Regime de apuração dos tributos federais pelo SN e ISSQN  por fora do SN conforme respectiva legislação municipal do tributo";
            case 3:
                return "Regime de apuração dos tributos federais e municipal por fora do SN conforme respectivas legilações federal e municipal de cada tributo";
            default:
                return "-";
        }
    }
    internal static string GetDescricaoRegimeEspecial(int? regEspTrib)
    {
        /*
           Tipos de Regimes Especiais de Tributação:
            0 - Nenhum;
            1 - Ato Cooperado (Cooperativa);
            2 - Estimativa;
            3 - Microempresa Municipal;
            4 - Notário ou Registrador;
            5 - Profissional Autônomo;
            6 - Sociedade de Profissionais;
         */
        switch (regEspTrib)
        {
            case 0:
                return "Nenhum";
            case 1:
                return "Ato Cooperado (Cooperativa)";
            case 2:
                return "Estimativa";
            case 3:
                return "Microempresa Municipal";
            case 4:
                return "Notário ou Registrador";
            case 5:
                return "Profissional Autônomo";
            case 6:
                return "Sociedade de Profissionais";
            default:
                return "-";
        }
    }

    internal static string GetDescricaoTipoImunidade(int? tpImunidade)
    {
        /*
           Tipos de Imunidades municipais:
            0 - Imunidade (tipo não informado na nota de origem);
            1 - Patrimônio, renda ou serviços, uns dos outros (CF88, Art 150, VI, a);
            2 - Entidades religiosas e templos de qualquer culto, inclusive suas organizações assistenciais e beneficentes (CF88, Art 150, VI, b);
            3 - Patrimônio, renda ou serviços dos partidos políticos, inclusive suas fundações, das entidades sindicais dos trabalhadores, das instituições de educação e de assistência social, sem fins lucrativos, atendidos os requisitos da lei (CF88, Art 150, VI, c);
            4 - Livros, jornais, periódicos e o papel destinado a sua impressão (CF88, Art 150, VI, d);
            5 - Fonogramas e videofonogramas musicais produzidos no Brasil contendo obras musicais ou literomusicais de autores brasileiros e/ou obras em geral interpretadas por artistas brasileiros bem como os suportes materiais ou arquivos digitais que os contenham, salvo na etapa de replicação industrial de mídias ópticas de leitura a laser.   (CF88, Art 150, VI, e);
         */
        switch (tpImunidade)
        {
            case 0:
                return "Nenhum";
            case 1:
                return "Patrimônio, renda ou serviços, uns dos outros";
            case 2:
                return "Entidades religiosas e templos de qualquer culto";
            case 3:
                return "Patrimônio, renda ou serviços dos partidos políticos";
            case 4:
                return "Livros, jornais, periódicos e o papel destinado a sua impressão";
            case 5:
                return "Fonogramas e videofonogramas musicais produzidos no Brasil";
            default:
                return "-";
        }
    }

    internal static string GetDescricaoTipoSuspensaoISSQN(int? tpSusp)
    {
        /*
           Opção para Exigibilidade Suspensa:

            1 - Exigibilidade do ISSQN Suspensa por Decisão Judicial;
            2 - Exigibilidade do ISSQN Suspensa por Processo Administrativo;
         */
        switch (tpSusp)
        {
            case 0:
                return "Não";
            case 1:
                return "Suspensa por Decisão Judicial";
            case 2:
                return "Suspensa por Processo Administrativo";
            default:
                return "-";
        }
    }
}
