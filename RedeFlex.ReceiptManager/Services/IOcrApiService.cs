using RedeFlex.ReceiptManager.Models;

namespace RedeFlex.ReceiptManager.Services
{
	public interface IOcrApiService
	{
		Task<OcrResult> UploadAndProcessFileAsync(Stream fileStream, string fileName);
	}
}
