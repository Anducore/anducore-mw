namespace MediaWorks.Core.AI;

/// <summary>
/// Rosto detectado em uma imagem. Coordenadas normalizadas (0–1)
/// relativas à imagem original. Landmarks: 5 pontos (olhos, nariz,
/// cantos da boca) também normalizados, no formato x1,y1,…,x5,y5.
/// </summary>
public sealed record FaceBox(
    float X, float Y, float W, float H,
    float Score,
    float[]? Landmarks = null);
