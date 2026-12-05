using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
namespace ST1Savall.Shared.Data;
[Table("ObrasAux")]
public class ObrasAux {
    [Key] public int IdObrasAux { get; set; }
    [Required, Column(TypeName = "char(5)"), StringLength(5)] public string Codigo { get; set; } = string.Empty;
    [Column(TypeName = "char(150)"), StringLength(150)] public string? EmailEncargado1 { get; set; }
    [Column(TypeName = "char(150)"), StringLength(150)] public string? EmailEncargado2 { get; set; }
    public bool GenerarDI { get; set; }
    [Column(TypeName = "char(150)"), StringLength(150)] public string? Productor { get; set; }
    public int? Anyo { get; set; }
    [Column(TypeName = "char(3)"), StringLength(3)] public string? CodigoDI { get; set; }
    public int? Contador { get; set; }
    [Column(TypeName = "char(20)"), StringLength(20)] public string? ProductorNif { get; set; }

    public List<string> CamposDiPendientes()
    {
        var campos = new List<string>();
        if (!GenerarDI) return campos;
        if (string.IsNullOrWhiteSpace(Productor)) campos.Add("Productor");
        if (string.IsNullOrWhiteSpace(ProductorNif)) campos.Add("NIF del productor");
        if (!Anyo.HasValue) campos.Add("Año");
        if (string.IsNullOrWhiteSpace(CodigoDI)) campos.Add("Código DI");
        if (!Contador.HasValue) campos.Add("Contador");
        return campos;
    }
}
