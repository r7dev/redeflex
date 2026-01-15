namespace RedeFlex.ImagingAPI.Services
{
	public interface IPdfService
	{
		Task<string> ExtractTextFromPdfAsync(Stream pdfStream);
		Task<List<Stream>> ConvertPdfToImagesAsync(Stream pdfStream);
	}
}
