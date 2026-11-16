using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Direction.NFSe.Danfe;

/// <summary>
/// Renderiza a <see cref="DanfeModelo.Simplificada"/> (versão simplificada, exigida pelo SEBRAE):
/// reproduz a página de impressão da consulta pública do Emissor Nacional
/// (nfse.gov.br/ConsultaPublica/NFSe/Impressao) — seções empilhadas, cada campo com o rótulo
/// acima do valor numa caixa, valores monetários com o prefixo "R$" e percentuais com o
/// sufixo "%". O HTML é montado em código (sem arquivo de template).
/// </summary>
internal sealed class DanfeSimplificadaHtmlRenderer
{
    private static readonly CultureInfo PtBR = new CultureInfo("pt-BR");

    private readonly DanfeOptions _options;
    private StringBuilder _sb = new StringBuilder();

    public DanfeSimplificadaHtmlRenderer(DanfeOptions options)
    {
        _options = options ?? new DanfeOptions();
    }

    public (string Html, IReadOnlyList<DanfeWarning> Warnings) Render(NFSeSchema nfse, DanfeEnvironment environment, DanfeStatus status)
    {
        if (nfse == null) throw new ArgumentNullException(nameof(nfse));
        if (nfse.infNFSe == null) throw new ArgumentException("NFSe.infNFSe não pode ser nulo", nameof(nfse));

        var inf = nfse.infNFSe;
        var dps = inf.DPS ?? throw new ArgumentException("NFSe.infNFSe.DPS não pode ser nulo", nameof(nfse));
        var infDps = dps.InfDPS ?? throw new ArgumentException("NFSe.infNFSe.DPS.InfDPS não pode ser nulo", nameof(nfse));
        if (string.IsNullOrWhiteSpace(inf.Id)) throw new ArgumentException("NFSe.infNFSe.Id não pode ser nulo/vazio", nameof(nfse));

        var warnings = new DanfeWarningCollector();

        if (_options.AutoInitializeMunicipios)
        {
            var basePath = _options.BasePath ?? AppContext.BaseDirectory;
            var estados = _options.EstadosCsvPath ?? Path.Combine(basePath, "assets", "estados.csv");
            var municipios = _options.MunicipiosCsvPath ?? Path.Combine(basePath, "assets", "municipios.csv");
            MunicipiosIbge.Initialize(estados, municipios);
        }

        _sb = new StringBuilder();

        AppendHead();

        if (environment != DanfeEnvironment.Production)
            _sb.Append("<div class=\"aviso\">NFS-e SEM VALIDADE JURÍDICA</div>");
        if (status == DanfeStatus.Cancelada)
            _sb.Append("<div class=\"aviso\">NFS-e CANCELADA</div>");
        else if (status == DanfeStatus.Substituida)
            _sb.Append("<div class=\"aviso\">NFS-e SUBSTITUÍDA</div>");

        var trib = infDps.valores?.trib;
        var tribMun = trib?.tribMun;
        var tribFed = trib?.tribFed;
        var pisCofins = tribFed?.piscofins;

        // Identificação da NFS-e
        Section("Identificação da NFS-e");
        Field("Chave de acesso", inf.Id!.Length > 3 ? inf.Id.Substring(3) : inf.Id);
        Field("Data de geração", FormatDataHora(inf.dhProc));
        Field("Versão", nfse.Versao);
        EndSection();

        // Identificação do DPS
        Section("Identificação do DPS");
        Field("Número", infDps.nDPS);
        Field("Série", infDps.serie.ToString(CultureInfo.InvariantCulture));
        Field("Data de emissão", FormatDataHora(infDps.dhEmi));
        Field("Versão", dps.Versao);
        EndSection();

        // Emitente
        var prest = infDps.prest;
        Section("Emitente");
        Field("Razão Social", inf.emit?.xNome ?? prest?.xNome);
        DocumentoField(inf.emit?.CNPJ ?? prest?.CNPJ, inf.emit?.CPF ?? prest?.CPF);
        Field("Inscrição Municipal", inf.emit?.IM ?? prest?.IM);
        Field("Situação Perante o Simples Nacional", GetDescricaoSimplesNacional(prest?.regTrib?.opSimpNac));
        Field("Regime Especial de Tributação", DanfeHtmlRenderer.GetDescricaoRegimeEspecial(prest?.regTrib?.regEspTrib));
        Field("Endereço do Estabelecimento/Domicílio", BuildEndereco(inf.emit?.enderNac));
        EndSection();

        // Tributação Municipal
        int? tpRetIssqn = tribMun?.tpRetISSQN;
        if (tpRetIssqn == null || tpRetIssqn.Value == 0)
            tpRetIssqn = tribMun?.BM?.tpRetISSQN;

        Section("Tributação Municipal");
        Field("Tributação do ISSQN", GetDescricaoTributacaoIssqn(tribMun?.tribISSQN));
        Field("País Resultado da Prestação de Serviço", tribMun?.cPaisResult);
        Field("Município de Incidência", MunicipioUf(ParseInt(inf.cLocIncid)) ?? inf.xLocIncid);
        Field("Tipo de Imunidade", tribMun?.tpImunidade.HasValue == true ? ComCodigo(tribMun.tpImunidade, DanfeHtmlRenderer.GetDescricaoTipoImunidade(tribMun.tpImunidade)) : null);
        Field("Suspensão do ISSQN", tribMun?.exigSusp != null ? ComCodigo(tribMun.exigSusp.tpSusp, DanfeHtmlRenderer.GetDescricaoTipoSuspensaoISSQN(tribMun.exigSusp.tpSusp)) : null);
        Field("Número processo suspensão", tribMun?.exigSusp?.nProcesso);
        Field("Benefício Municipal - BM", tribMun?.BM != null && tribMun.BM.nBM != 0 ? tribMun.BM.nBM.ToString(CultureInfo.InvariantCulture) : null);
        Money("Valor do Serviço", infDps.valores?.vServPrest?.vServ);
        Money("Desconto incondicionado", infDps.valores?.vDescCondIncond?.vDescIncond);
        Money("Total Deduções/Reduções", inf.valores?.vCalcDR);
        Money("Total Benefício Municipal", inf.valores?.vCalcBM);
        Money("Base de Cálculo", inf.valores?.vBC);
        Percent("Alíquota", inf.valores?.pAliqAplic);
        Money("Valor do ISSQN", inf.valores?.vISSQN);
        Field("Retenção", GetDescricaoRetencaoIssqn(tpRetIssqn));
        EndSection();

        // Outras Informações
        Section("Outras Informações");
        Field("Versão da Aplicação", inf.verAplic);
        Field("Ambiente Gerador", GetDescricaoAmbienteGerador(inf.ambGer));
        Field("Situação da NFS-e", GetDescricaoSituacao(inf.cStat, status));
        EndSection();

        // Tomador
        var toma = infDps.toma;
        Section("Tomador");
        if (toma != null)
        {
            DocumentoField(toma.CNPJ, toma.CPF, toma.NIF);
            Field("Inscrição Municipal", toma.IM);
            Field("Nome/Razão Social", toma.xNome);
            Field("Endereço do Estabelecimento/Domicílio", BuildEndereco(toma.end));
            Field("Telefone", FormatTelefone(toma.fone));
            Field("Email", toma.email);
        }
        else
        {
            Field("Nome/Razão Social", "Tomador não identificado");
        }
        EndSection();

        // Intermediário (só quando informado)
        var interm = infDps.interm;
        if (interm != null)
        {
            Section("Intermediário");
            DocumentoField(interm.CNPJ, interm.CPF, interm.NIF);
            Field("Inscrição Municipal", interm.IM);
            Field("Nome/Razão Social", interm.xNome);
            Field("Endereço do Estabelecimento/Domicílio", BuildEndereco(interm.end));
            Field("Telefone", FormatTelefone(interm.fone));
            Field("Email", interm.email);
            EndSection();
        }

        // Serviço Prestado
        var serv = infDps.serv;
        var cLocPrest = serv?.locPrest?.cLocPrestacao;
        Section("Serviço Prestado");
        Field("País", !string.IsNullOrWhiteSpace(serv?.locPrest?.cPaisPrestacao) ? serv!.locPrest!.cPaisPrestacao : (cLocPrest.HasValue && cLocPrest.Value != 0 ? "Brasil" : null));
        Field("Município", cLocPrest.HasValue && cLocPrest.Value != 0 ? MunicipioUf(cLocPrest) ?? inf.xLocPrestacao : inf.xLocPrestacao);
        Field("Código de Tributação Nacional", CodigoDescricao(serv?.cServ?.cTribNac, inf.xTribNac));
        var nbs = NbsCodigo(serv?.cServ?.cNBS);
        Field("Item da NBS correspondente ao serviço prestado", CodigoDescricao(nbs, inf.xNBS));
        Field("Descrição do serviço", serv?.cServ?.xDescServ);
        EndSection();

        // Informações Complementares
        Section("Informações Complementares");
        Field("Número de documento de responsabilidade técnica", serv?.infoCompl?.idDocTec);
        Field("Documento de referência", serv?.infoCompl?.docRef);
        Field("Informações complementares", JoinNaoVazios(serv?.infoCompl?.xInfComp, inf.xOutInf));
        Field("Número do Pedido, Ordem de Compra, Ordem de Serviço ou Projeto que autorize a prestação do serviço em operações B2B", null);
        Field("Itens do Pedido, Ordem de Compra, Ordem de Serviço ou Projeto", null);
        EndSection();

        // IBS/CBS (reforma tributária) — ausente para emitente MEI
        var dpsIbs = infDps.IBSCBS;
        var nfseIbs = inf.IBSCBS;
        if (dpsIbs != null || nfseIbs != null)
        {
            var gIbsCbs = dpsIbs?.valores?.trib?.gIBSCBS;
            var cst = gIbsCbs?.CST;

            Section("IBS/CBS");
            Field("Código de Situação Tributária", string.IsNullOrWhiteSpace(cst) ? null : CodigoDescricao(cst, DanfeHtmlRenderer.GetDescricaoCSTIBSCBS(cst)));
            Field("Código de Classificação Tributária", CodigoDescricao(gIbsCbs?.cClassTrib, GetDescricaoClassTrib(gIbsCbs?.cClassTrib)));
            Field("Item da NBS correspondente ao serviço prestado", CodigoDescricao(nbs, inf.xNBS));
            Field("Código indicador da operação", CodigoDescricao(dpsIbs?.cIndOp, GetDescricaoIndOp(dpsIbs?.cIndOp)));
            Money("Base de cálculo para IBS/CBS", nfseIbs?.valores?.vBC);
            Money("Valores de Reemb./Repasse/Ressarc.", nfseIbs?.valores?.vCalcReeRepRes);
            Percent("Alíquota CBS", nfseIbs?.valores?.fed?.pCBS);
            Percent("Redução Alíquota CBS", nfseIbs?.valores?.fed?.pRedAliqCBS);
            Percent("Alíquota Efetiva CBS", nfseIbs?.valores?.fed?.pAliqEfetCBS);
            Money("Valor CBS Total", nfseIbs?.totCIBS?.gCBS?.vCBS);
            Percent("Alíquota IBS Estadual", nfseIbs?.valores?.uf?.pIBSUF);
            Percent("Redução Alíquota IBS Estadual", nfseIbs?.valores?.uf?.pRedAliqUF);
            Percent("Alíquota Efetiva IBS Estadual", nfseIbs?.valores?.uf?.pAliqEfetUF);
            Money("Valor IBS Estadual", nfseIbs?.totCIBS?.gIBS?.gIBSUFTot?.vIBSUF);
            Percent("Alíquota IBS Municipal", nfseIbs?.valores?.mun?.pIBSMun);
            Percent("Redução Alíquota IBS Municipal", nfseIbs?.valores?.mun?.pRedAliqMun);
            Percent("Alíquota Efetiva IBS Municipal", nfseIbs?.valores?.mun?.pAliqEfetMun);
            Money("Valor IBS Municipal", nfseIbs?.totCIBS?.gIBS?.gIBSMunTot?.vIBSMun);
            Money("Valor IBS Total", nfseIbs?.totCIBS?.gIBS?.vIBSTot);
            EndSection();
        }

        // Tributação Federal
        Section("Tributação Federal");
        Field("Situação tributária do PIS/COFINS", GetDescricaoCstPisCofins(pisCofins?.CST));
        Money("Base de cálculo PIS/COFINS", pisCofins?.vBCPisCofins);
        Percent("PIS - Alíquota", pisCofins?.pAliqPis);
        Money("PIS - Débito Apuração Própria", pisCofins?.vPis);
        Percent("COFINS - Alíquota", pisCofins?.pAliqCofins);
        Money("COFINS - Débito Apuração Própria", pisCofins?.vCofins);
        Field("Descrição Contribuições Sociais - Retidas", pisCofins?.tpRetPisCofins.HasValue == true ? DanfeHtmlRenderer.GetDescricaoTipoRetencaoPisCofins(pisCofins.tpRetPisCofins) : null);
        Money("IRRF", tribFed?.vRetIRRF);
        Money("Contribuições Sociais - Retidas", tribFed?.vRetCSLL);
        Money("Contribuição Previdenciária - Retida", tribFed?.vRetCP);
        EndSection();

        // Total dos tributos (Lei nº 12.741/2012)
        var totTrib = trib?.totTrib;
        Section("Total dos tributos");
        if (totTrib?.pTotTribSN is decimal pSn && pSn != 0)
        {
            Percent("Simples Nacional", pSn);
        }
        else if (totTrib?.vTotTrib != null && totTrib.pTotTrib == null)
        {
            Money("Federal", totTrib.vTotTrib.vTotTribFed);
            Money("Estadual", totTrib.vTotTrib.vTotTribEst);
            Money("Municipal", totTrib.vTotTrib.vTotTribMun);
        }
        else
        {
            Percent("Federal", totTrib?.pTotTrib?.pTotTribFed);
            Percent("Estadual", totTrib?.pTotTrib?.pTotTribEst);
            Percent("Municipal", totTrib?.pTotTrib?.pTotTribMun);
        }
        EndSection();

        _sb.Append("</div></body></html>");

        return (_sb.ToString(), warnings.Warnings);
    }

    // ---------------------------------------------------------------- HTML

    private void AppendHead()
    {
        _sb.Append("<!doctype html><html><head><meta charset=\"utf-8\" /><title>NFS-e</title><style>");
        _sb.Append(@"
            * { box-sizing: border-box; }
            html, body { margin: 0; padding: 0; background: #fff; color: #212529; }
            body { font-family: ").Append(_options.FontFamily ?? "Roboto, Arial, Helvetica, sans-serif;").Append(@" font-size: ").Append(_options.FontSize ?? "16px;").Append(@" line-height: 1.5; }
            .page { padding: 12mm 9mm 12mm 9mm; }
            .aviso { color: #c00000; font-weight: 700; font-size: 18px; text-align: center; border: 2px solid #c00000; padding: 6px; margin: 0 18px 16px 18px; }
            .secao { padding: 0 18px; }
            .secao h2 { font-size: 22px; font-weight: 700; margin: 0 0 12px 0; line-height: 1.2; }
            .sep { border: 0; border-top: 3px solid #a0a0a0; margin: 18px 0 22px 0; }
            .campo { margin-bottom: 14px; page-break-inside: avoid; }
            .rotulo { margin-bottom: 7px; }
            .caixa { border: 1px solid #ced4da; padding: 8px 14px; min-height: 42px; word-wrap: break-word; overflow-wrap: break-word; }
            table.grupo { width: 100%; border-collapse: collapse; table-layout: fixed; }
            table.grupo td { border: 1px solid #ced4da; padding: 8px 14px; height: 42px; vertical-align: middle; }
            table.grupo td.add { width: 48px; padding: 8px 0; text-align: center; font-size: 13px; background: #fff; }
            .pre { white-space: pre-wrap; }
        ");
        _sb.Append("</style></head><body><div class=\"page\">");
    }

    private void Section(string titulo)
    {
        _sb.Append("<div class=\"secao\"><h2>").Append(Encode(titulo)).Append("</h2>");
    }

    private void EndSection()
    {
        _sb.Append("</div><hr class=\"sep\" />");
    }

    private void Field(string rotulo, string? valor)
    {
        _sb.Append("<div class=\"campo\"><div class=\"rotulo\">").Append(Encode(rotulo)).Append("</div>")
           .Append("<div class=\"caixa pre\">").Append(Encode(OrDash(valor))).Append("</div></div>");
    }

    private void Money(string rotulo, decimal? valor)
    {
        _sb.Append("<div class=\"campo\"><div class=\"rotulo\">").Append(Encode(rotulo)).Append("</div>")
           .Append("<table class=\"grupo\"><tr><td class=\"add\">R$</td><td>")
           .Append(Encode((valor ?? 0M).ToString("N2", PtBR)))
           .Append("</td></tr></table></div>");
    }

    private void Percent(string rotulo, decimal? valor)
    {
        _sb.Append("<div class=\"campo\"><div class=\"rotulo\">").Append(Encode(rotulo)).Append("</div>")
           .Append("<table class=\"grupo\"><tr><td>")
           .Append(Encode((valor ?? 0M).ToString("N2", PtBR)))
           .Append("</td><td class=\"add\">%</td></tr></table></div>");
    }

    private void DocumentoField(string? cnpj, string? cpf, string? nif = null)
    {
        if (!string.IsNullOrWhiteSpace(cpf))
            Field("CPF", Helper.FormatCpf(cpf));
        else if (!string.IsNullOrWhiteSpace(cnpj))
            Field("CNPJ", Helper.FormatCnpj(cnpj));
        else if (!string.IsNullOrWhiteSpace(nif))
            Field("NIF", nif);
        else
            Field("CNPJ", null);
    }

    private static string Encode(string s) => Helper.HtmlEncode(s);

    private static string OrDash(string? s) => string.IsNullOrWhiteSpace(s) ? "-" : s!.Trim();

    // ---------------------------------------------------------- Formatação

    // Mesmo formato da página do Emissor Nacional: "03/11/2026 às 11:56:27-03:00".
    private static string? FormatDataHora(DateTimeOffset? dh) =>
        dh.HasValue ? $"{dh.Value.ToString("dd/MM/yyyy", PtBR)} às {dh.Value.ToString("HH:mm:ss", PtBR)}{dh.Value.ToString("zzz", PtBR)}" : null;

    private static string? FormatDataHora(DateTime dh) =>
        dh == default ? null : FormatDataHora(new DateTimeOffset(dh));

    private static string? FormatDataHora(string? dh) =>
        DateTimeOffset.TryParse(dh, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? FormatDataHora(parsed) : dh;

    private static string? FormatTelefone(string? fone)
    {
        if (string.IsNullOrWhiteSpace(fone)) return null;
        var d = Helper.OnlyDigits(fone!);
        if (d.Length == 10) return $"({d.Substring(0, 2)}){d.Substring(2, 4)}-{d.Substring(6)}";
        if (d.Length == 11) return $"({d.Substring(0, 2)}){d.Substring(2, 5)}-{d.Substring(7)}";
        return fone;
    }

    private static int? ParseInt(string? s) => int.TryParse(s, out var v) ? v : (int?)null;

    private static string? MunicipioUf(int? codigoIbge)
    {
        if (!codigoIbge.HasValue || codigoIbge.Value == 0) return null;
        var mun = MunicipiosIbge.GetMunicipio(codigoIbge);
        if (mun == null || string.IsNullOrWhiteSpace(mun.Nome)) return null;
        return string.IsNullOrWhiteSpace(mun.Uf) ? mun.Nome : $"{mun.Nome}/{mun.Uf}";
    }

    // "RUA DO PARQUE , 361 , Bairro JD ATLANTICO , CEP 74343245 , Goiânia/GO"
    private static string? BuildEndereco(EnderNac? end)
    {
        if (end == null) return null;
        return BuildEndereco(end.xLgr, end.nro, end.xCpl, end.xBairro, end.CEP, MunicipioUf(ParseInt(end.cMun)));
    }

    private static string? BuildEndereco(EndSimples? endereco)
    {
        if (endereco == null) return null;

        if (endereco.endExt != null)
        {
            var cidade = JoinNaoVazios(endereco.endExt.xCidade, endereco.endExt.xEstProvReg, endereco.endExt.cPais, separador: "/");
            return BuildEndereco(endereco.xLgr, endereco.nro, endereco.xCpl, endereco.xBairro, endereco.endExt.cEndPost, cidade);
        }

        var cep = endereco.endNac?.CEP ?? (endereco as end)?.CEP;
        return BuildEndereco(endereco.xLgr, endereco.nro, endereco.xCpl, endereco.xBairro, cep, MunicipioUf(endereco.endNac?.cMun));
    }

    private static string? BuildEndereco(string? xLgr, string? nro, string? xCpl, string? xBairro, string? cep, string? municipio)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(xLgr)) partes.Add(xLgr!.Trim());

        var numero = (nro ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(xCpl)) numero = $"{numero} /{xCpl!.Trim()}".Trim();
        if (numero.Length > 0) partes.Add(numero);

        if (!string.IsNullOrWhiteSpace(xBairro)) partes.Add($"Bairro {xBairro!.Trim()}");
        if (!string.IsNullOrWhiteSpace(cep)) partes.Add($"CEP {Helper.OnlyDigits(cep!)}");
        if (!string.IsNullOrWhiteSpace(municipio)) partes.Add(municipio!);

        return partes.Count == 0 ? null : string.Join(" , ", partes);
    }

    private static string? JoinNaoVazios(string? a, string? b, string? c = null, string separador = "\n")
    {
        var partes = new List<string>();
        foreach (var p in new[] { a, b, c })
            if (!string.IsNullOrWhiteSpace(p)) partes.Add(p!.Trim());
        return partes.Count == 0 ? null : string.Join(separador, partes);
    }

    private static string? CodigoDescricao(string? codigo, string? descricao)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return string.IsNullOrWhiteSpace(descricao) ? null : descricao;
        if (string.IsNullOrWhiteSpace(descricao) || descricao == "-" || descricao == codigo) return codigo;
        return $"{codigo} - {descricao}";
    }

    private static string ComCodigo(int? codigo, string descricao) =>
        !codigo.HasValue || descricao == "-" ? descricao : $"{codigo} - {descricao}";

    private static string? NbsCodigo(int? cNbs) =>
        cNbs.HasValue && cNbs.Value != 0 ? cNbs.Value.ToString("000000000", CultureInfo.InvariantCulture) : null;

    // ----------------------------------------------- Descrições (portal nacional)

    private static string? GetDescricaoSimplesNacional(int? opSimpNac) => opSimpNac switch
    {
        1 => "Não Optante",
        2 => "Microempreendedor Individual (MEI)",
        3 => "Microempresa ou Empresa de Pequeno Porte (ME/EPP)",
        _ => null
    };

    private static string? GetDescricaoTributacaoIssqn(int? tribISSQN) => tribISSQN switch
    {
        1 => "1 - Operação Tributável",
        2 => "2 - Imunidade",
        3 => "3 - Exportação de Serviço",
        4 => "4 - Não Incidência",
        _ => null
    };

    private static string? GetDescricaoRetencaoIssqn(int? tpRetISSQN) => tpRetISSQN switch
    {
        1 => "1 - Não Retido",
        2 => "2 - Retido pelo Tomador",
        3 => "3 - Retido pelo Intermediário",
        _ => null
    };

    private static string? GetDescricaoAmbienteGerador(int ambGer) => ambGer switch
    {
        1 => "1 - Prefeitura",
        2 => "2 - Sefin Nacional NFS-e",
        _ => null
    };

    private static string GetDescricaoSituacao(int cStat, DanfeStatus status)
    {
        if (status == DanfeStatus.Cancelada) return "NFS-e Cancelada";
        if (status == DanfeStatus.Substituida) return "NFS-e Substituída";

        return cStat switch
        {
            100 => "100 - NFS-e Gerada",
            101 => "101 - NFS-e de Substituição Gerada",
            102 => "102 - NFS-e de Decisão Judicial",
            103 => "103 - NFS-e Avulsa",
            0 => "NFS-e Gerada",
            _ => cStat.ToString(CultureInfo.InvariantCulture)
        };
    }

    // O portal exibe "Não informado" quando a DPS não traz CST de PIS/COFINS (ou traz "00 - Nenhum").
    private static string GetDescricaoCstPisCofins(string? cst)
    {
        if (string.IsNullOrWhiteSpace(cst) || cst == "00") return "Não informado";
        return cst!;
    }

    // Descrições exibidas pelo portal nacional; códigos sem descrição conhecida aparecem só com o código.
    private static string? GetDescricaoClassTrib(string? cClassTrib) => cClassTrib switch
    {
        "000001" => "Situações tributadas integralmente pelo IBS e CBS.",
        _ => null
    };

    private static string? GetDescricaoIndOp(string? cIndOp) => cIndOp switch
    {
        "100301" => "Demais serviços, em operações onerosas - Local do domicílio principal do adquirente residente ou domiciliado no País. Nas aquisições indicadas no art. 11, §4º, II, considera-se domicílio principal do adquirente o estabelecimentro matriz",
        _ => null
    };
}
