using RedeFlex.ReceiptManager.Models;

namespace RedeFlex.ReceiptManager.Services
{
	public class OcrApiService : IOcrApiService
	{
		private readonly HttpClient _httpClient;

		public OcrApiService(HttpClient httpClient)
		{
			_httpClient = httpClient;
		}

		public async Task<OcrResult> UploadAndProcessFileAsync(Stream fileStream, string fileName)
		{
			using var content = new MultipartFormDataContent();
			using var streamContent = new StreamContent(fileStream);

			content.Add(streamContent, "file", fileName);

			var response = await _httpClient.PostAsync("/api/ocr/extract", content);

			if (response.IsSuccessStatusCode)
			{
				return await response.Content.ReadFromJsonAsync<OcrResult>()
					   ?? new OcrResult { Success = false, Message = "Erro ao processar resposta." };
			}

			return new OcrResult
			{
				Success = false,
				Message = $"Erro na API: {response.StatusCode}"
			};
		}
	}
}
