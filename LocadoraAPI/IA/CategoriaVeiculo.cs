namespace LocadoraAPI.IA;

/// <summary>Categorias usadas pela recomendação de veículo (Sprint 08).</summary>
public enum CategoriaVeiculo
{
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
