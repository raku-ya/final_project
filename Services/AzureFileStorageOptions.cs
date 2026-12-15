namespace FinalProject.Services
{
    public sealed class AzureFileStorageOptions
    {
        public string? ConnectionString { get; set; }

        public string? ServiceUri { get; set; }

        public string ContainerName { get; set; } = string.Empty;

        public int ReadSasDurationMinutes { get; set; } = 15;
    }
}
