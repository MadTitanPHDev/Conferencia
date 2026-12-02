namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Termos da planilha de perfumarias, referência e genéricos.
/// Liga ao cadastro pelo nome da pessoa; não cria pessoa nova.
/// </summary>
public static class MapaCompradorPlanilha
{
    public const string Perfumaria = "Perfumaria";
    public const string Referencia = "Referencia";
    public const string Genericos = "Genericos";

    public static IReadOnlyList<(string Termo, string Pessoa, string Linha)> Termos { get; } =
    [
        ..Da(Perfumaria, "Maria",
            "Perf geral + Falteiro", "Abbott", "Apis Flora", "Babysec", "Cor&Ton", "Danone(Leites)",
            "Eurofral", "Falamed/Abs (Mulher Ativa)", "Fralda popular InovaCare/ Vitaplus", "GPZ",
            "Maf(Biosintetica)", "Mantecorp", "Mili", "Nestle", "OL P&G", "Omron", "Promoções Perfumaria",
            "Ricosol", "Tena", "Turma M/ Pom Pom/ Bigfral"),
        ..Da(Perfumaria, "Luara",
            "Avent COTE", "Baruel", "Closeup/Oral B", "Coty", "Dermo", "Des Dove/ Rex (150)250ml/ Clinical",
            "Duracell", "Eudora", "Fixodent", "Granado", "Havaianas", "Huggies", "Kuka", "Mam", "Neopan",
            "Nutrasenior", "OAZ", "Plenitud", "Principia"),
        ..Da(Perfumaria, "Maju",
            "Above 150ml", "ALTF+F6", "Alva", "Anjo", "Belessa/ Hana Penina", "Bellaphytus", "Confort Master",
            "DentalClean", "Giovanna Baby", "Hipopo", "labotrat", "Maquiagem", "Nivea", "Nutrisse", "Ox",
            "Renova", "Sustagen", "Tint Casting/ Imedia", "Tint Kol/ Soft/ Bigen"),
        ..Da(Referencia, "Juliana",
            "Ache", "Astra", "Bayer", "Genom", "GSK (haleon)", "Hypera", "Libbs", "Mili", "Popular",
            "Puran/Zinpass", "sanofi", "Sigma"),
        ..Da(Referencia, "Rafael",
            "Abbott", "Biolab", "Gross", "kenvue", "Marjan", "PBM", "Procter", "Servier", "Torrent", "Zambom"),
        ..Da(Referencia, "Mayara",
            "ALTF+F6", "COTE", "Liberado"),
        ..Da(Genericos, "Hillary",
            "Biosintetica", "Biolab", "Althaia", "EMS Similar", "Eurofarma", "Herbamed", "Hertz", "Merck",
            "Natulab", "NutraVitton", "Pharlab", "Supley", "União Quimica", "Vitafor"),
        ..Da(Genericos, "Vinicius",
            "Catarinense", "Athletica", "Airela", "Cimed", "Geolab", "Globo", "Legrand", "Neo Quimica",
            "Nova Quimica", "Prati", "Qualynutri", "Sandoz", "Teuto", "Vitamedic"),
        ..Da(Genericos, "Ernani",
            "EM", "Germed", "Integral", "Uevo")
    ];

    private static IEnumerable<(string Termo, string Pessoa, string Linha)> Da(
        string linha,
        string pessoa,
        params string[] termos)
        => termos.Select(termo => (termo, pessoa, linha));
}
