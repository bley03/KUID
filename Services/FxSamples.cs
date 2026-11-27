using System.Collections.Generic;

namespace KUID.Services
{
    /// <summary>Efectos de ejemplo del motor v2 (los mismos archivos que hay en tools/fx). Sirven de prueba y de plantilla.</summary>
    public static class FxSamples
    {
        public const string Tormenta = @"{
  ""engine"": 2,
  ""name"": ""Tormenta"",
  ""layers"": [
    {
      ""type"": ""particles"",
      ""max"": 200,
      ""rate"": 110,
      ""emit"": ""top"",
      ""life"": [
        0.8,
        1.4
      ],
      ""speed"": [
        520,
        720
      ],
      ""angle"": [
        78,
        84
      ],
      ""size"": [
        1,
        1.6
      ],
      ""shape"": ""streak"",
      ""stretch"": 9,
      ""alignToVelocity"": true,
      ""alpha"": [
        0.25,
        0.55
      ],
      ""alphaOverLife"": [
        1,
        1
      ],
      ""colors"": [
        ""#9FB8D8""
      ]
    },
    {
      ""type"": ""particles"",
      ""max"": 12,
      ""rate"": 1.2,
      ""prewarm"": 8,
      ""emit"": ""area"",
      ""life"": [
        7,
        11
      ],
      ""speed"": [
        6,
        16
      ],
      ""angle"": [
        0,
        360
      ],
      ""size"": [
        120,
        220
      ],
      ""sizeOverLife"": [
        0.8,
        1.2
      ],
      ""alpha"": [
        0.05,
        0.1
      ],
      ""alphaOverLife"": [
        0,
        1,
        1,
        0
      ],
      ""shape"": ""glow"",
      ""colors"": [
        ""#5A6B8C""
      ]
    },
    {
      ""type"": ""bolt"",
      ""interval"": [
        2.5,
        6
      ],
      ""life"": [
        0.18,
        0.4
      ],
      ""segments"": 14,
      ""jitter"": 0.12,
      ""branchChance"": 0.3,
      ""maxBranches"": 4,
      ""width"": 2.2,
      ""color"": ""#D6E8FF"",
      ""flash"": 0.28
    }
  ]
}";

        public const string Humo = @"{
  ""engine"": 2,
  ""name"": ""Humo"",
  ""behind"": true,
  ""layers"": [
    {
      ""type"": ""particles"",
      ""max"": 110,
      ""rate"": 13,
      ""prewarm"": 6,
      ""emit"": ""bottom"",
      ""life"": [
        6,
        10
      ],
      ""speed"": [
        45,
        80
      ],
      ""angle"": [
        255,
        285
      ],
      ""gravity"": -8,
      ""drag"": 0.2,
      ""turbulence"": 28,
      ""turbulenceFreq"": 0.35,
      ""spin"": [
        -20,
        20
      ],
      ""size"": [
        40,
        70
      ],
      ""sizeOverLife"": [
        0.5,
        1.6
      ],
      ""alpha"": [
        0.1,
        0.2
      ],
      ""alphaOverLife"": [
        0,
        1,
        0.6,
        0
      ],
      ""shape"": ""glow"",
      ""colors"": [
        ""#8A8F98"",
        ""#6B7078""
      ],
      ""colorTo"": ""#2B2E33""
    }
  ]
}";

        public const string Confeti = @"{
  ""engine"": 2,
  ""name"": ""Confeti"",
  ""layers"": [
    {
      ""type"": ""particles"",
      ""max"": 160,
      ""rate"": 30,
      ""prewarm"": 4,
      ""emit"": ""top"",
      ""life"": [
        5,
        8
      ],
      ""speed"": [
        60,
        150
      ],
      ""angle"": [
        60,
        120
      ],
      ""gravity"": 60,
      ""drag"": 0.5,
      ""turbulence"": 45,
      ""turbulenceFreq"": 0.8,
      ""spin"": [
        -360,
        360
      ],
      ""size"": [
        4,
        8
      ],
      ""alpha"": [
        0.85,
        1
      ],
      ""alphaOverLife"": [
        1,
        1,
        1,
        0
      ],
      ""shape"": ""square"",
      ""colors"": [
        ""#FF4D6D"",
        ""#FFD166"",
        ""#06D6A0"",
        ""#4CC9F0"",
        ""#B388FF""
      ]
    }
  ]
}";

        public static IReadOnlyList<(string Id, string Json)> All { get; } = new[]
        {
            ("tormenta", Tormenta),
            ("humo", Humo),
            ("confeti", Confeti),
        };
    }
}
