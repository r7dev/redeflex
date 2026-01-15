using Tesseract;

namespace RedeFlex.ImagingAPI.Services
{
	public class TesseractOcrService : IOcrService
	{
		private readonly string _tessDataPath;

		public TesseractOcrService(IConfiguration configuration)
		{
			_tessDataPath = configuration["Tesseract:DataPath"] ?? "./tessdata";
		}

		public async Task<string> ProcessImageAsync(Stream imageStream)
		{
			return await Task.Run(() =>
			{
				using var engine = new TesseractEngine(_tessDataPath, "por", EngineMode.Default);
				using var memoryStream = new MemoryStream();

				imageStream.CopyTo(memoryStream);
				var imageBytes = memoryStream.ToArray();

				using var img = Pix.LoadFromMemory(imageBytes);
				using var page = engine.Process(img);

				var result = page.GetMeanConfidence();

				return page.GetText();
			});
		}
	}
}
