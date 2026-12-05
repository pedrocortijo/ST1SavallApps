using System.Drawing;
using DevExpress.Drawing;
using DevExpress.Utils;
using DevExpress.XtraPrinting.BarCode;
using DevExpress.XtraPrinting;
using DevExpress.XtraPrinting.Drawing;
using DevExpress.XtraReports.UI;
using ST1Savall.Shared.Data;

namespace ST1Savall.API.Services;

public partial class DocumentoDiInforme : XtraReport
{
    public DocumentoDiInforme(string numero, DateTime fecha, ObrasAux aux, ObraComunSage50 obra, ClienteSage50 cliente, Parametro p, string cif, string matricula, ArticuloSage50 articulo, string ler, int kg, Planta planta, List<(string Tipo, string? Url)> urls, byte[]? firmaPoseedor, byte[]? firmaTransportista, byte[]? firmaReceptor)
    {
        InitializeComponent();
        xrTableCell9.Text = numero; xrTableCell11.Text = fecha.ToString("dd/MM/yyyy");
        xrTableCell5.Text = aux.Productor?.Trim(); xrTableCell8.Text = aux.ProductorNif?.Trim();
        xrTableCell14.Text = cliente.Nombre.Trim(); xrTableCell16.Text = cliente.Cif.Trim();
        xrTableCell18.Text = cliente.Libre1.Trim(); xrTableCell20.Text = $"{obra.Nombre.Trim()} {obra.Direccion.Trim()}";
        xrTableCell23.Text = p.Empresa.Trim(); xrTableCell25.Text = cif.Trim(); xrTableCell27.Text = p.Nima?.Trim(); xrTableCell29.Text = p.AutorizacionTransporte?.Trim();
        xrTableCell32.Text = matricula.Trim(); xrTableCell48.Text = (kg / 1000m).ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("es-ES"));
        xrTableCell55.Text = planta.Nombre?.Trim(); xrTableCell57.Text = planta.Cif?.Trim(); xrTableCell59.Text = planta.Nima?.Trim(); xrTableCell61.Text = planta.Autorizacion?.Trim();
        xrTableCell52.Text = $"{planta.Direccion?.Trim()} {planta.CodigoPostal?.Trim()} {planta.Poblacion?.Trim()}";
        xrCheckBox1.Checked = true;
        var codigo = string.Concat(ler.Where(char.IsDigit));
        var casilla = codigo switch { "150101" => xrCheckBox7, "170504" => xrCheckBox3, "170101" => xrCheckBox8, "170107" => xrCheckBox4, "170102" => xrCheckBox9, "170904" when articulo.Nombre.Contains("yeso", StringComparison.OrdinalIgnoreCase) => xrCheckBox6, "170904" when articulo.Nombre.Contains("fibra de vidrio", StringComparison.OrdinalIgnoreCase) => xrCheckBox13, "170904" => xrCheckBox5, "170201" => xrCheckBox10, "170202" => xrCheckBox11, "170203" => xrCheckBox12, "020103" => xrCheckBox14, "170802" => xrCheckBox16, "200101" => xrCheckBox18, "200202" => xrCheckBox19, "170604" => xrCheckBox17, _ => null };
        if (casilla is not null) casilla.Checked = true;
        else { xrCheckBox3.Text = $"{ler} - {articulo.Nombre.Trim()}"; xrCheckBox3.Checked = true; }
        AsignarFirma(xrPictureBox3, firmaPoseedor);
        AsignarFirma(xrPictureBox1, firmaTransportista);
        AsignarFirma(xrPictureBox2, firmaReceptor);
        xrBarCode2.Text = numero;
        var x = 100f;
        foreach (var deca in urls.Take(2))
        {
            var label = new XRLabel { Dpi = 254, Text = $"DeCA {deca.Tipo}", LocationFloat = new PointFloat(x, 2325), SizeF = new SizeF(300, 35), Font = new DXFont("Arial", 8) };
            var qr = new XRBarCode { Dpi = 254, Text = deca.Url!, LocationFloat = new PointFloat(x, 2360), SizeF = new SizeF(180, 180), AutoModule = true, ShowText = false, Symbology = new QRCodeGenerator { CompactionMode = QRCodeCompactionMode.Byte, ErrorCorrectionLevel = QRCodeErrorCorrectionLevel.M, Version = QRCodeVersion.AutoVersion } };
            Detail.Controls.Add(label); Detail.Controls.Add(qr); x += 1340;
        }
        Detail.HeightF = 2580;
    }

    private static void AsignarFirma(XRPictureBox control, byte[]? imagen)
    {
        control.Visible = imagen is { Length: > 0 };
        if (!control.Visible) return;
        control.ImageSource = new ImageSource(false, imagen!);
        control.Sizing = ImageSizeMode.ZoomImage;
        control.BringToFront();
    }
}
