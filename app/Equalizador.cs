using System.Collections.Generic;

namespace AutonexoSom;

public static class Equalizador
{
    public const double LimiteDb = 12;

    public static readonly int[] Frequencias = { 60, 150, 400, 1000, 2500, 6000, 14000 };

    /// <summary>Ganho de cada frequência, em dB.</summary>
    public static readonly IReadOnlyDictionary<ModoDeSom, double[]> Modos = new Dictionary<ModoDeSom, double[]>
    {
        [ModoDeSom.Musica] = new[] { 3.0, 1.5, -1, 0, 1, 2, 3 },
        // Diálogo na frente sem perder o peso das explosões.
        [ModoDeSom.Filme] = new[] { 2.5, 0.5, -1, 1.5, 3, 1.5, 1 },
        [ModoDeSom.Voz] = new[] { -8.0, -4, 0, 2.5, 4, 1, -2 },
        // Passos e tiros ficam entre 2 e 6 kHz.
        [ModoDeSom.Jogo] = new[] { -1.0, -1, -1.5, 1, 4, 4, 1 },
        // Sem o grave que atravessa a parede.
        [ModoDeSom.Noite] = new[] { -10.0, -5, 0, 1.5, 2, 0, -2 },
    };
}
