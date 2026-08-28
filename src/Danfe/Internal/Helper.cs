using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using QRCoder;

namespace Direction.NFSe.Danfe
{
    internal static class Helper
    {
        public static string NullToDash(string? s) => string.IsNullOrWhiteSpace(s) ? "-" : s!;

        public static string NullToDash(int? i) => i == null || i == 0 ? "-" : i.Value.ToString();
        public static string HtmlEncode(string s) =>
            WebUtility.HtmlEncode(s ?? string.Empty);

        public static string BuildEndereco(EndSimples? end)
        {
            if (end == null) return "-";
            var sb = new StringBuilder();

            sb.Append(end.xLgr);
            if (!string.IsNullOrWhiteSpace(end.nro))
                sb.Append(", ").Append(end.nro);
            if (!string.IsNullOrWhiteSpace(end.xCpl))
                sb.Append(", ").Append(end.xCpl);
            if (!string.IsNullOrWhiteSpace(end.xBairro))
                sb.Append(" - ").Append(end.xBairro);

            return sb.ToString();
        }
        public static string BuildEndereco(EnderNac? end)
        {
            if (end == null) return "-";
            var sb = new StringBuilder();

            sb.Append(end.xLgr);
            if (!string.IsNullOrWhiteSpace(end.nro))
                sb.Append(", ").Append(end.nro);
            if (!string.IsNullOrWhiteSpace(end.xCpl))
                sb.Append(", ").Append(end.xCpl);
            if (!string.IsNullOrWhiteSpace(end.xBairro))
                sb.Append(" - ").Append(end.xBairro);

            return sb.ToString();
        }

        public static string BuildDescricaoServicoHtml(string? desc)
        {
            if (string.IsNullOrWhiteSpace(desc)) return "-";
            // encode e depois quebra linha em <br/>
            var encoded = HtmlEncode(desc!);
            return encoded.Replace("\r\n", "<br/>").Replace("\n", "<br/>");
        }

        private static void AppendWithSeparator(StringBuilder sb, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                if (sb.Length > 0) sb.Append(" | ");
                sb.Append(value);
            }
        }

        public static string BuildInfComplementares(Servico? serv, NFSeSubstituida? subst, bool incluirNbs = true)
        {
            if (serv?.cServ == null) return "";

            var sb = new StringBuilder();

            if (subst != null)
            {
                AppendWithSeparator(sb, $"<b>NFSe Subst:</b> {subst.chSubstda}");
            }

            if (serv.infoCompl != null)
            {
                if (!string.IsNullOrEmpty(serv.infoCompl.idDocTec))
                    AppendWithSeparator(sb, $"Identificador de Responsabilidade Técnica: {serv.infoCompl.idDocTec} \n");

                if (!string.IsNullOrEmpty(serv.infoCompl.xInfComp))
                    AppendWithSeparator(sb, serv.infoCompl.xInfComp);
            }

            if (incluirNbs && serv.cServ.cNBS != 0)
            {
                AppendWithSeparator(sb, $"<b>NBS:</b> {serv.cServ.cNBS}");
            }

            return sb.Length == 0 ? "-" : sb.ToString();
        }

        // Usado apenas pelo template danfe-nota-control.html: combina o texto de
        // "xOutInf" (informado pela prefeitura, separado por "|") com as
        // informações complementares já extraídas por BuildInfComplementares (sem o NBS,
        // que já aparece em "Dados do Serviço Prestado" nesse leiaute).
        public static string BuildInfComplementaresControl(string? xOutInf, Servico? serv, NFSeSubstituida? subst)
        {
            var sb = new StringBuilder();

            if (!string.IsNullOrWhiteSpace(xOutInf))
            {
                // Não faz HtmlEncode: o texto já vem da prefeitura (XML assinado) e pode
                // conter marcação própria (ex.: "<br>"), no mesmo espírito de
                // BuildInfComplementares logo abaixo, que também não escapa seu conteúdo.
                foreach (var parte in xOutInf!.Split('|'))
                {
                    var trimmed = parte.Trim();
                    if (trimmed.Length == 0) continue;
                    if (sb.Length > 0) sb.Append("<br/>");
                    sb.Append(trimmed);
                }
            }

            var extra = BuildInfComplementares(serv, subst, incluirNbs: false);
            if (!string.IsNullOrWhiteSpace(extra) && extra != "-")
            {
                if (sb.Length > 0) sb.Append("<br/>");
                sb.Append(extra);
            }

            return sb.Length == 0 ? "-" : sb.ToString();
        }

        public static DateTime? TryParseDate(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                return dt;
            return null;
        }

        public static DateTime? TryParseDateTime(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                return dt;
            return null;
        }

        public static string FormatCnpj(string? cnpj)
        {
            if (string.IsNullOrWhiteSpace(cnpj)) return "-";
            var digits = OnlyDigits(cnpj!);
            if (digits.Length == 14)
                return Convert.ToUInt64(digits).ToString(@"00\.000\.000\/0000\-00");
            return cnpj!;
        }
        public static string FormatCpf(string? cpf)
        {
            if (string.IsNullOrWhiteSpace(cpf)) return "-";
            var digits = OnlyDigits(cpf!);
            if (digits.Length == 11)
                return Convert.ToUInt64(digits).ToString(@"000\.000\.000\-00");
            return cpf!;
        }

        public static string FormatCep(string? cep)
        {
            if (string.IsNullOrEmpty(cep)) return "-";
            var digits = OnlyDigits(cep!);
            if (digits.Length == 8)
                return Convert.ToUInt64(digits).ToString(@"00000\-000");
            return cep!;
        }

        public static string FormatTelefone(string? fone)
        {
            if (string.IsNullOrWhiteSpace(fone)) return "-";
            var digits = OnlyDigits(fone!);
            if (digits.Length == 10)
                return Convert.ToUInt64(digits).ToString(@"\(00\) 0000\-0000");
            if (digits.Length == 11)
                return Convert.ToUInt64(digits).ToString(@"\(00\) 00000\-0000");
            return fone!;
        }

        public static string FormatNbs(string? cNbs)
        {
            if (string.IsNullOrWhiteSpace(cNbs)) return "-";
            var digits = OnlyDigits(cNbs!);
            if (digits.Length != 9) return cNbs!;
            return $"{digits.Substring(0, 1)}.{digits.Substring(1, 4)}.{digits.Substring(5, 2)}.{digits.Substring(7, 2)}";
        }

        public static string OnlyDigits(string s)
        {
            var sb = new StringBuilder(s?.Length ?? 0);
            if (s != null)
            {
                foreach (var c in s)
                    if (char.IsDigit(c))
                        sb.Append(c);
            }
            return sb.ToString();
        }
        public static byte[] GetQrCode(string texto, int tamanhoPixels = 20)
        {
            // Gera PNG diretamente (evita System.Drawing, melhora compatibilidade em Linux/containers)
            using var qrGenerator = new QRCodeGenerator();
            using var qrData = qrGenerator.CreateQrCode(texto, QRCodeGenerator.ECCLevel.Q);
            var pngQr = new PngByteQRCode(qrData);
            return pngQr.GetGraphic(tamanhoPixels);
        }
        public static string Limit(this string? texto, int maxChars = 80)
        {
            if (string.IsNullOrEmpty(texto)) return string.Empty;
            if (texto?.Length <= maxChars)
                return texto;

            var corte = texto!.Substring(0, maxChars - 3); // reserva espaço para "..."
            var ultimoEspaco = corte.LastIndexOf(' ');

            if (ultimoEspaco > 0)
                corte = corte.Substring(0, ultimoEspaco);

            return corte + "...";
        }

        internal static string? GetLogo(string logoPath)
        {
            if (!File.Exists(logoPath)) return null;

            var imageBytes = File.ReadAllBytes(logoPath);
            return Convert.ToBase64String(imageBytes);
        }

        internal static string RemoveBlock(string html, string beginMarker, string endMarker)
        {
            // Remove inclusive markers
            var pattern = $"{Regex.Escape(beginMarker)}.*?{Regex.Escape(endMarker)}";
            return Regex.Replace(html, pattern, "", RegexOptions.Singleline);
        }

        public static string ApplyConditionalSections(string html, bool hasTomador, bool hasIntermediario, bool hasDestinatario = false, bool hasLogoEmpresa = false, bool isDestinatarioProprioTomador = false)
        {
            // TOMADOR
            if (hasTomador)
            {
                html = RemoveBlock(html, "<!-- TOMADOR:BEGIN_NOT_IDENTIFIED -->", "<!-- TOMADOR:END_NOT_IDENTIFIED -->");
            }
            else
            {
                html = RemoveBlock(html, "<!-- TOMADOR:BEGIN_IDENTIFIED -->", "<!-- TOMADOR:END_IDENTIFIED -->");
            }

            // INTERMEDIÁRIO
            if (hasIntermediario)
            {
                html = RemoveBlock(html, "<!-- INTERMEDIARIO:BEGIN_NOT_IDENTIFIED -->", "<!-- INTERMEDIARIO:END_NOT_IDENTIFIED -->");
            }
            else
            {
                html = RemoveBlock(html, "<!-- INTERMEDIARIO:BEGIN_IDENTIFIED -->", "<!-- INTERMEDIARIO:END_IDENTIFIED -->");
            }

            // DESTINATÁRIO
            if (hasDestinatario)
            {
                html = RemoveBlock(html, "<!-- DESTINATARIO:BEGIN_PROPRIO_TOMADOR -->", "<!-- DESTINATARIO:END_PROPRIO_TOMADOR -->");
                html = RemoveBlock(html, "<!-- DESTINATARIO:BEGIN_NOT_IDENTIFIED -->", "<!-- DESTINATARIO:END_NOT_IDENTIFIED -->");
            }
            else if (isDestinatarioProprioTomador)
            {
                html = RemoveBlock(html, "<!-- DESTINATARIO:BEGIN_IDENTIFIED -->", "<!-- DESTINATARIO:END_IDENTIFIED -->");
                html = RemoveBlock(html, "<!-- DESTINATARIO:BEGIN_NOT_IDENTIFIED -->", "<!-- DESTINATARIO:END_NOT_IDENTIFIED -->");
            }
            else
            {
                html = RemoveBlock(html, "<!-- DESTINATARIO:BEGIN_IDENTIFIED -->", "<!-- DESTINATARIO:END_IDENTIFIED -->");
                html = RemoveBlock(html, "<!-- DESTINATARIO:BEGIN_PROPRIO_TOMADOR -->", "<!-- DESTINATARIO:END_PROPRIO_TOMADOR -->");
            }

            // LOGO DA EMPRESA (opcional, danfe-nota-control.html): só remove o bloco quando
            // nenhuma logo foi informada; quando informada, os marcadores (comentários HTML)
            // seguem no lugar mas não têm efeito visual.
            if (!hasLogoEmpresa)
            {
                html = RemoveBlock(html, "<!-- LOGO_EMPRESA:BEGIN -->", "<!-- LOGO_EMPRESA:END -->");
            }

            return html;
        }
    }
}
