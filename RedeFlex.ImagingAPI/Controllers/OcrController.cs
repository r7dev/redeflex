using Microsoft.AspNetCore.Mvc;
using RedeFlex.ImagingAPI.Models;
using RedeFlex.ImagingAPI.Services;
using System.Text.RegularExpressions;

namespace RedeFlex.ImagingAPI.Controllers
{
	[Route("api/[controller]")]
	[ApiController]
	public class OcrController : ControllerBase
	{
		private readonly IOcrService _ocrService;
		private readonly IPdfService _pdfService;
		private readonly ILogger<OcrController> _logger;

		public OcrController(
			IOcrService ocrService,
			IPdfService pdfService,
			ILogger<OcrController> logger)
		{
			_ocrService = ocrService;
			_pdfService = pdfService;
			_logger = logger;
		}

		[HttpPost("extract")]
		[RequestSizeLimit(52428800)] // 50MB
		public async Task<ActionResult<OcrResult>> ExtractLinhaDigitavel(IFormFile file)
		{
			if (file == null || file.Length == 0)
			{
				return BadRequest(new OcrResult
				{
					Success = false,
					Message = "Nenhum arquivo foi enviado."
				});
			}

			var allowedExtensions = new[] { ".pdf", ".png", ".jpg", ".jpeg", ".bmp", ".tiff" };
			var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

			if (!allowedExtensions.Contains(extension))
			{
				return BadRequest(new OcrResult
				{
					Success = false,
					Message = "Formato de arquivo não suportado. Use PDF ou imagens."
				});
			}

			try
			{
				string allText = "";

				using var stream = file.OpenReadStream();

				if (extension == ".pdf")
				{
					_logger.LogInformation("Processando arquivo PDF: {FileName}", file.FileName);

					// PASSO 1: Tentar extrair texto diretamente do PDF
					allText = await _pdfService.ExtractTextFromPdfAsync(stream);

					// PASSO 2: Se não há texto ou texto insuficiente, fazer OCR
					if (string.IsNullOrWhiteSpace(allText) || allText.Length < 50)
					{
						_logger.LogInformation("PDF não contém texto selecionável - aplicando OCR");

						// Resetar stream para converter para imagens
						stream.Position = 0;
						var images = await _pdfService.ConvertPdfToImagesAsync(stream);

						allText = ""; // Limpar texto anterior

						foreach (var imageStream in images)
						{
							var text = await _ocrService.ProcessImageAsync(imageStream);
							allText += text + "\n";
							imageStream.Dispose();
						}

						_logger.LogInformation("OCR aplicado em {Count} páginas", images.Count);
					}
					else
					{
						_logger.LogInformation("Texto extraído diretamente do PDF (sem OCR necessário)");
					}
				}
				else
				{
					_logger.LogInformation("Processando imagem: {FileName}", file.FileName);
					allText = await _ocrService.ProcessImageAsync(stream);
				}

				var result = ExtractLinhaDigitavelFromText(allText);
				result.RawText = allText;

				if (result.Success)
				{
					_logger.LogInformation("Linha digitável encontrada: {Linha}", result.LinhaDigitavel);
				}
				else
				{
					_logger.LogWarning("Linha digitável não encontrada no arquivo: {FileName}", file.FileName);
				}

				return Ok(result);
			}
			catch (Exception ex)
			{
				_logger.LogError(ex, "Erro ao processar arquivo: {FileName}", file.FileName);
				return StatusCode(500, new OcrResult
				{
					Success = false,
					Message = $"Erro ao processar arquivo: {ex.Message}"
				});
			}
		}

		private OcrResult ExtractLinhaDigitavelFromText(string text)
		{
			var result = new OcrResult();

			// ESTRATÉGIA 1: Tentar encontrar linha digitável completa (formatada ou não)
			var linhasCompletas = FindCompleteLinhaDigitavel(text);

			// ESTRATÉGIA 2: Se não encontrou completa, tentar reconstruir de partes separadas
			if (!linhasCompletas.Any())
			{
				linhasCompletas = ReconstructLinhaFromParts(text);
			}

			// ESTRATÉGIA 3: Procurar código de barras (44 dígitos) e converter
			if (!linhasCompletas.Any())
			{
				linhasCompletas = FindFromCodigoBarras(text);
			}

			if (linhasCompletas.Any())
			{
				result.PossiveisLinhas = linhasCompletas.Distinct().ToList();
				result.Success = true;
				result.LinhaDigitavel = result.PossiveisLinhas.First();
				result.Message = result.PossiveisLinhas.Count > 1
					? $"Encontradas {result.PossiveisLinhas.Count} possíveis linhas digitáveis."
					: "Linha digitável encontrada com sucesso.";
			}
			else
			{
				result.Success = false;
				result.Message = "Não foi possível identificar a linha digitável no documento.";
			}

			return result;
		}

		private List<string> FindCompleteLinhaDigitavel(string text)
		{
			var results = new List<string>();

			// Limpar texto mantendo números e pontos
			var cleanText = Regex.Replace(text, @"[^\d\.\s]", " ");

			// Padrões para linha digitável de boletos (47-48 dígitos)
			var patterns = new[]
			{
				// Padrão formatado: XXXXX.XXXXX XXXXX.XXXXXX XXXXX.XXXXXX X XXXXXXXXXXXXXX
				@"\d{5}[\.\s]?\d{5}[\.\s]+\d{5}[\.\s]?\d{6}[\.\s]+\d{5}[\.\s]?\d{6}[\.\s]+\d[\.\s]+\d{14}",
				// Padrão sem formatação (47 ou 48 dígitos seguidos)
				@"\d{47,48}(?!\d)"
			};

			foreach (var pattern in patterns)
			{
				var matches = Regex.Matches(cleanText, pattern);

				foreach (Match match in matches)
				{
					var linha = Regex.Replace(match.Value, @"[^\d]", "");

					if (linha.Length >= 47 && linha.Length <= 48)
					{
						results.Add(FormatLinhaDigitavel(linha));
					}
				}
			}

			return results;
		}

		private List<string> ReconstructLinhaFromParts(string text)
		{
			var results = new List<string>();

			// Extrair todos os grupos de dígitos (com ou sem pontos)
			var numberGroups = Regex.Matches(text, @"[\d\.]+")
				.Select(m => Regex.Replace(m.Value, @"[^\d]", ""))
				.Where(s => s.Length >= 5)
				.ToList();

			// Procurar padrão de 3 grupos seguidos que formem linha digitável
			// Formato esperado: XXXXX.XXXXX (10-11 dígitos), XXXXX.XXXXXX (11-12 dígitos), XXXXX.XXXXXX (11-12 dígitos)
			// Depois: X (1 dígito) e XXXXXXXXXXXXXX (14 dígitos)

			for (int i = 0; i < numberGroups.Count - 2; i++)
			{
				var part1 = numberGroups[i];
				var part2 = numberGroups[i + 1];
				var part3 = numberGroups[i + 2];

				// Verificar se os 3 primeiros grupos têm tamanhos compatíveis
				if ((part1.Length == 10 || part1.Length == 11) &&
					(part2.Length == 11 || part2.Length == 12) &&
					(part3.Length == 11 || part3.Length == 12))
				{
					// Tentar encontrar os últimos 2 componentes (dígito verificador + valor)
					string? part4 = null;
					string? part5 = null;

					// Procurar nas próximas posições
					for (int j = i + 3; j < Math.Min(i + 6, numberGroups.Count); j++)
					{
						if (numberGroups[j].Length == 1 && part4 == null)
						{
							part4 = numberGroups[j];
						}
						else if (numberGroups[j].Length == 14 && part5 == null)
						{
							part5 = numberGroups[j];
						}
					}

					// Se encontrou todas as partes, reconstruir
					if (part4 != null && part5 != null)
					{
						var linha = part1 + part2 + part3 + part4 + part5;

						// Remover dígitos verificadores intermediários se necessário
						linha = Regex.Replace(linha, @"[^\d]", "");

						if (linha.Length >= 47 && linha.Length <= 48)
						{
							results.Add(FormatLinhaDigitavel(linha));
						}
					}
				}
			}

			return results;
		}

		private List<string> FindFromCodigoBarras(string text)
		{
			var results = new List<string>();

			// Procurar código de barras (44 dígitos)
			var matches = Regex.Matches(text, @"\d{44}");

			foreach (Match match in matches)
			{
				var codigoBarras = match.Value;

				// Converter código de barras para linha digitável
				// Formato do código de barras: AAABC.DDDDX.DDDDD.DDDDDY.DDDDD.DDDDDDZ.K.VVVVVVVVVVVVVV
				// onde A=banco, B=moeda, C=campo livre, D=campos, X,Y,Z=DV, K=DV geral, V=valor

				try
				{
					var linha = ConvertCodigoBarrasToLinhaDigitavel(codigoBarras);
					if (!string.IsNullOrEmpty(linha))
					{
						results.Add(FormatLinhaDigitavel(linha));
					}
				}
				catch
				{
					// Ignorar erros de conversão
				}
			}

			return results;
		}

		private string? ConvertCodigoBarrasToLinhaDigitavel(string codigoBarras)
		{
			if (codigoBarras.Length != 44)
				return null;

			// Extrair campos do código de barras
			var banco = codigoBarras.Substring(0, 3);      // Posição 1-3
			var moeda = codigoBarras.Substring(3, 1);       // Posição 4
			var fatorVenc = codigoBarras.Substring(5, 4);   // Posição 6-9
			var valor = codigoBarras.Substring(9, 10);      // Posição 10-19
			var campoLivre = codigoBarras.Substring(19, 25); // Posição 20-44

			// Montar linha digitável
			// Campo 1: AAABC.CCCCX
			var campo1 = banco + moeda + campoLivre.Substring(0, 5);
			var dv1 = CalcularDV(campo1);
			campo1 = campo1.Substring(0, 5) + campo1.Substring(5) + dv1;

			// Campo 2: CCCCC.CCCCCY
			var campo2 = campoLivre.Substring(5, 10);
			var dv2 = CalcularDV(campo2);
			campo2 = campo2 + dv2;

			// Campo 3: CCCCC.CCCCZ
			var campo3 = campoLivre.Substring(15, 10);
			var dv3 = CalcularDV(campo3);
			campo3 = campo3 + dv3;

			// Campo 4: K (DV geral)
			var campo4 = codigoBarras.Substring(4, 1);

			// Campo 5: VVVVVVVVVVVVVV
			var campo5 = fatorVenc + valor;

			return campo1 + campo2 + campo3 + campo4 + campo5;
		}

		private string CalcularDV(string campo)
		{
			// Módulo 10 para cálculo do DV
			var sequencia = "2121212121";
			var soma = 0;

			for (int i = 0; i < campo.Length; i++)
			{
				var digito = int.Parse(campo[campo.Length - 1 - i].ToString());
				var multiplicador = int.Parse(sequencia[i % sequencia.Length].ToString());
				var produto = digito * multiplicador;

				soma += produto > 9 ? produto - 9 : produto;
			}

			var resto = soma % 10;
			return resto == 0 ? "0" : (10 - resto).ToString();
		}

		private string FormatLinhaDigitavel(string linha)
		{
			if (linha.Length < 47) return linha;

			// Formato: XXXXX.XXXXX XXXXX.XXXXXX XXXXX.XXXXXX X XXXXXXXXXXXXXX
			return $"{linha.Substring(0, 5)}.{linha.Substring(5, 5)} " +
				   $"{linha.Substring(10, 5)}.{linha.Substring(15, 6)} " +
				   $"{linha.Substring(21, 5)}.{linha.Substring(26, 6)} " +
				   $"{linha.Substring(32, 1)} " +
				   $"{linha.Substring(33, 14)}";
		}

		[HttpGet("health")]
		public IActionResult Health()
		{
			return Ok(new { status = "healthy", timestamp = DateTime.UtcNow });
		}
	}
}
