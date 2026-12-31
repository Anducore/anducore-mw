namespace MediaWorks.Services.Ai;

/// <summary>Operações vetoriais para embeddings de IA.</summary>
public static class VectorMath
{
    public static float[] NormalizeL2(float[] v)
    {
        var n = MathF.Sqrt(v.Sum(x => x * x));
        if (n > 0) for (var i = 0; i < v.Length; i++) v[i] /= n;
        return v;
    }

    /// <summary>Similaridade de cosseno entre dois vetores.</summary>
    public static float Cosine(float[] a, float[] b)
    {
        var n = Math.Min(a.Length, b.Length);
        float dot = 0, na = 0, nb = 0;
        for (var i = 0; i < n; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
        return na > 0 && nb > 0 ? dot / (MathF.Sqrt(na) * MathF.Sqrt(nb)) : 0;
    }
}
