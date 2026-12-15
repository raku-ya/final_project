

using System.ComponentModel.DataAnnotations;

namespace FinalProject.Services
{
    public class AcsEmailOptions
{
    public const string SectionName = "Acs";

    [Required] public string ConnectionString { get; set; } = "";
    [Required] public string SenderAddress { get; set; } = "";
}
}