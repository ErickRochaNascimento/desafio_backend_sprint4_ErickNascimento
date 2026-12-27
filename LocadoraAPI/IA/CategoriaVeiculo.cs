namespace LocadoraAPI.IA;

/// <summary>Categorias usadas pela recomendação de veículo (Sprint 08).</summary>
public enum CategoriaVeiculo
{
    // Categorias atuais (26/12/2026). Economico, Intermediario, SUV e
    // Utilitario ficam só para ler registros antigos do banco; não são
    // mais oferecidos nas telas nem no cadastro pelo chat.
    Subcompacto,
    Compacto,
    Medio,
    Grande,
    ExtraGrande,
    SuvCompacto,
    SuvGrande,
    SuvCompacto4x4,
    SuvGrande4x4,
    ForaDeEstrada,
    Minivan,
    Esportivo,
    PicapeCompacta,
    Picape,
    Economico,
    Intermediario,
    SUV,
    Utilitario
}

/// <summary>Tipos de câmbio usados pela recomendação de veículo (Sprint 08).</summary>
public enum TipoCambio
{
    Manual,
    Automatico
}

/// <summary>
/// Tipo de motorização do veículo: híbrido, elétrico ou combustão.
/// Gravado no banco como texto (Combustao, Hibrido, Eletrico); a tela
/// e o chat mostram com acento.
/// </summary>
public enum TipoMotorizacao
{
    Combustao,
    Hibrido,
    Eletrico
}
