using Docnet.Core;
using Docnet.Core.Models;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;

namespace RedeFlex.ImagingAPI.Services
{
	public class PdfService : IPdfService
	{
		private readonly ILogger<PdfService> _logger;

		public PdfService(ILogger<PdfService> logger)
		{
			_logger = logger;
		}

		public async Task<string> ExtractTextFromPdfAsync(Stream pdfStream)
		{
			return await Task.Run(() =>
			{
				var allText = new StringBuilder();

				try
				{
					// Criar cópia do stream para não afetar o original
					using var memoryStream = new MemoryStream();
					pdfStream.CopyTo(memoryStream);
					memoryStream.Position = 0;

					using var pdfReader = new PdfReader(memoryStream);
					using var pdfDocument = new PdfDocument(pdfReader);

					for (int i = 1; i <= pdfDocument.GetNumberOfPages(); i++)
					{
						var page = pdfDocument.GetPage(i);
						var strategy = new SimpleTextExtractionStrategy();
						var text = PdfTextExtractor.GetTextFromPage(page, strategy);

						if (!string.IsNullOrWhiteSpace(text))
						{
							allText.AppendLine(text);
							_logger.LogInformation("Texto extraído da página {Page}: {Length} caracteres",
								i, text.Length);
						}
					}

					var result = allText.ToString();

					if (string.IsNullOrWhiteSpace(result))
					{
						_logger.LogInformation("Nenhum texto encontrado no PDF - provavelmente é escaneado");
					}
					else
					{
						_logger.LogInformation("Total de texto extraído: {Length} caracteres", result.Length);
					}

					return result;
				}
				catch (Exception ex)
				{
					_logger.LogWarning(ex, "Erro ao extrair texto do PDF - será necessário OCR");
					return string.Empty;
				}
			});
		}

		public async Task<List<Stream>> ConvertPdfToImagesAsync(Stream pdfStream)
		{
			return await Task.Run(() =>
			{
				var images = new List<Stream>();

				try
				{
					// Converter stream para byte array
					using var memoryStream = new MemoryStream();
					pdfStream.CopyTo(memoryStream);
					var pdfBytes = memoryStream.ToArray();

					using var docReader = DocLib.Instance.GetDocReader(
						pdfBytes,
						new PageDimensions(1920, 1080));

					for (int i = 0; i < docReader.GetPageCount(); i++)
					{
						using var pageReader = docReader.GetPageReader(i);
						var rawBytes = pageReader.GetImage();
						var width = pageReader.GetPageWidth();
						var height = pageReader.GetPageHeight();

						var imgStream = new MemoryStream();

						using (var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb))
						{
							var bitmapData = bitmap.LockBits(
								new Rectangle(0, 0, width, height),
								ImageLockMode.WriteOnly,
								bitmap.PixelFormat);

							System.Runtime.InteropServices.Marshal.Copy(
								rawBytes, 0, bitmapData.Scan0, rawBytes.Length);

							bitmap.UnlockBits(bitmapData);
							bitmap.Save(imgStream, ImageFormat.Png);
						}

						imgStream.Position = 0;
						images.Add(imgStream);

						_logger.LogInformation("Página {Page} convertida para imagem ({Width}x{Height})",
							i + 1, width, height);
					}
				}
				catch (Exception ex)
				{
					_logger.LogError(ex, "Erro ao converter PDF para imagens");
				}

				return images;
			});
		}
	}
}
