using System.Collections.Generic;

namespace KUID.Services
{
    /// <summary>Efectos de ejemplo del motor v2 (los mismos archivos que hay en tools/fx): tres nuevos y los 11 clásicos recreados.</summary>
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

        public const string Lluvia = @"{
  ""engine"": 2,
  ""name"": ""Lluvia neón"",
  ""allowColor"": true,
  ""layers"": [
    {
      ""type"": ""particles"",
      ""count"": 80,
      ""max"": 220,
      ""emit"": ""top"",
      ""life"": [
        5,
        5
      ],
      ""speed"": [
        382,
        622
      ],
      ""angle"": [
        93.5,
        96.7
      ],
      ""size"": [
        1.0,
        1.6
      ],
      ""stretch"": 11,
      ""shape"": ""streak"",
      ""alignToVelocity"": true,
      ""alpha"": [
        0.25,
        0.6
      ],
      ""alphaOverLife"": [
        1,
        1
      ],
      ""colors"": [
        ""#8FB8FF""
      ],
      ""windInfluence"": 140
    }
  ]
}";

        public const string Nieve = @"{
  ""engine"": 2,
  ""name"": ""Nieve suave"",
  ""allowColor"": true,
  ""layers"": [
    {
      ""type"": ""particles"",
      ""count"": 57,
      ""max"": 220,
      ""emit"": ""top"",
      ""wrap"": true,
      ""life"": [
        50,
        80
      ],
      ""speed"": [
        18,
        50
      ],
      ""angle"": [
        80,
        100
      ],
      ""size"": [
        2.4,
        6.8
      ],
      ""alpha"": [
        0.4,
        0.9
      ],
      ""alphaOverLife"": [
        [
          0,
          0
        ],
        [
          0.04,
          1
        ],
        [
          0.96,
          1
        ],
        [
          1,
          0
        ]
      ],
      ""turbulence"": 14,
      ""turbulenceFreq"": 0.239,
      ""windInfluence"": 45,
      ""halo"": 2.6,
      ""haloAlpha"": 0.28,
      ""colors"": [
        ""#FFFFFF""
      ]
    }
  ]
}";

        public const string Brasas = @"{
  ""engine"": 2,
  ""name"": ""Brasas flotantes"",
  ""allowColor"": true,
  ""layers"": [
    {
      ""type"": ""particles"",
      ""count"": 40,
      ""max"": 220,
      ""emit"": ""bottom"",
      ""life"": [
        2,
        6
      ],
      ""speed"": [
        25,
        70
      ],
      ""angle"": [
        262,
        278
      ],
      ""size"": [
        1.8,
        5.6
      ],
      ""alpha"": [
        0.85,
        0.85
      ],
      ""alphaOverLife"": [
        [
          0,
          1
        ],
        [
          0.6,
          1
        ],
        [
          1,
          0
        ]
      ],
      ""pulse"": [
        1.6,
        1.6
      ],
      ""pulseDepth"": 0.18,
      ""turbulence"": 10,
      ""turbulenceFreq"": 0.318,
      ""windInfluence"": 30,
      ""halo"": 3.4,
      ""haloAlpha"": 0.4,
      ""colors"": [
        ""#FF8A3D""
      ]
    }
  ]
}";

        public const string Estrellas = @"{
  ""engine"": 2,
  ""name"": ""Cielo estrellado"",
  ""allowColor"": true,
  ""layers"": [
    {
      ""type"": ""particles"",
      ""count"": 111,
      ""max"": 220,
      ""emit"": ""area"",
      ""wrap"": true,
      ""life"": [
        50,
        70
      ],
      ""speed"": [
        0.4,
        4
      ],
      ""angle"": [
        0,
        0
      ],
      ""size"": [
        1.4,
        4.0
      ],
      ""alpha"": [
        0.3,
        0.9
      ],
      ""alphaOverLife"": [
        [
          0,
          0
        ],
        [
          0.04,
          1
        ],
        [
          0.96,
          1
        ],
        [
          1,
          0
        ]
      ],
      ""pulse"": [
        0.13,
        0.4
      ],
      ""pulseDepth"": 0.65,
      ""halo"": 3.6,
      ""haloAlpha"": 0.3,
      ""colors"": [
        ""#FFFFE0""
      ]
    },
    {
      ""type"": ""particles"",
      ""count"": 17,
      ""max"": 60,
      ""emit"": ""area"",
      ""wrap"": true,
      ""life"": [
        50,
        70
      ],
      ""speed"": [
        0.4,
        3
      ],
      ""angle"": [
        0,
        0
      ],
      ""size"": [
        10,
        13
      ],
      ""alpha"": [
        0.5,
        1
      ],
      ""alphaOverLife"": [
        [
          0,
          0
        ],
        [
          0.04,
          1
        ],
        [
          0.96,
          1
        ],
        [
          1,
          0
        ]
      ],
      ""pulse"": [
        0.13,
        0.4
      ],
      ""pulseDepth"": 0.65,
      ""shape"": ""star"",
      ""colors"": [
        ""#FFFFE0""
      ]
    }
  ]
}";

        public const string Aurora = @"{
  ""engine"": 2,
  ""name"": ""Aurora boreal"",
  ""behind"": true,
  ""allowColor"": true,
  ""layers"": [
    {
      ""type"": ""curtain"",
      ""count"": 4,
      ""colors"": [
        ""#3DFFB0""
      ]
    }
  ]
}";

        public const string Luciernagas = @"{
  ""engine"": 2,
  ""name"": ""Luciérnagas"",
  ""allowColor"": true,
  ""layers"": [
    {
      ""type"": ""particles"",
      ""count"": 14,
      ""max"": 80,
      ""emit"": ""area"",
      ""wrap"": true,
      ""life"": [
        25,
        45
      ],
      ""speed"": [
        4,
        14
      ],
      ""angle"": [
        0,
        360
      ],
      ""size"": [
        2.8,
        6.0
      ],
      ""alpha"": [
        1,
        1
      ],
      ""alphaOverLife"": [
        [
          0,
          0
        ],
        [
          0.04,
          1
        ],
        [
          0.96,
          1
        ],
        [
          1,
          0
        ]
      ],
      ""pulse"": [
        0.095,
        0.25
      ],
      ""pulseDepth"": 0.92,
      ""turbulence"": 14,
      ""turbulenceFreq"": 0.3,
      ""halo"": 6,
      ""haloAlpha"": 0.6,
      ""colors"": [
        ""#C8FF5A""
      ]
    }
  ]
}";

        public const string Burbujas = @"{
  ""engine"": 2,
  ""name"": ""Burbujas"",
  ""allowColor"": true,
  ""layers"": [
    {
      ""type"": ""particles"",
      ""count"": 22,
      ""max"": 120,
      ""emit"": ""bottom"",
      ""wrap"": true,
      ""life"": [
        30,
        60
      ],
      ""speed"": [
        14,
        48
      ],
      ""angle"": [
        266.5,
        273.5
      ],
      ""size"": [
        5,
        18
      ],
      ""alpha"": [
        0.3,
        0.6
      ],
      ""alphaOverLife"": [
        [
          0,
          0
        ],
        [
          0.04,
          1
        ],
        [
          0.96,
          1
        ],
        [
          1,
          0
        ]
      ],
      ""turbulence"": 9,
      ""turbulenceFreq"": 0.191,
      ""windInfluence"": 20,
      ""shape"": ""bubble"",
      ""colors"": [
        ""#9FD8FF""
      ]
    }
  ]
}";

        public const string Meteoros = @"{
  ""engine"": 2,
  ""name"": ""Meteoros"",
  ""allowColor"": true,
  ""layers"": [
    {
      ""type"": ""particles"",
      ""rate"": 0.5,
      ""max"": 10,
      ""emit"": ""top"",
      ""life"": [
        0.9,
        1.5
      ],
      ""speed"": [
        380,
        640
      ],
      ""angle"": [
        28,
        42
      ],
      ""size"": [
        1.4,
        2.2
      ],
      ""stretch"": 22,
      ""shape"": ""streak"",
      ""tail"": true,
      ""alignToVelocity"": true,
      ""alpha"": [
        0.75,
        1
      ],
      ""alphaOverLife"": [
        [
          0,
          0
        ],
        [
          0.1,
          1
        ],
        [
          0.8,
          1
        ],
        [
          1,
          0
        ]
      ],
      ""halo"": 5.5,
      ""haloAlpha"": 0.6,
      ""colors"": [
        ""#FFFFFF""
      ]
    }
  ]
}";

        public const string Petalos = @"{
  ""engine"": 2,
  ""name"": ""Pétalos"",
  ""allowColor"": true,
  ""layers"": [
    {
      ""type"": ""particles"",
      ""count"": 22,
      ""max"": 120,
      ""emit"": ""top"",
      ""wrap"": true,
      ""life"": [
        40,
        80
      ],
      ""speed"": [
        20,
        46
      ],
      ""angle"": [
        80,
        100
      ],
      ""size"": [
        4.8,
        10.4
      ],
      ""alpha"": [
        0.45,
        0.9
      ],
      ""alphaOverLife"": [
        [
          0,
          0
        ],
        [
          0.04,
          1
        ],
        [
          0.96,
          1
        ],
        [
          1,
          0
        ]
      ],
      ""turbulence"": 16,
      ""turbulenceFreq"": 0.207,
      ""swing"": 40,
      ""windInfluence"": 40,
      ""shape"": ""petal"",
      ""colors"": [
        ""#FFB7D5""
      ]
    }
  ]
}";

        public const string Orbes = @"{
  ""engine"": 2,
  ""name"": ""Orbes"",
  ""allowColor"": true,
  ""layers"": [
    {
      ""type"": ""particles"",
      ""count"": 9,
      ""max"": 60,
      ""emit"": ""area"",
      ""wrap"": true,
      ""life"": [
        60,
        120
      ],
      ""speed"": [
        0,
        6
      ],
      ""angle"": [
        0,
        360
      ],
      ""size"": [
        16,
        60
      ],
      ""alpha"": [
        0.12,
        0.3
      ],
      ""alphaOverLife"": [
        [
          0,
          0
        ],
        [
          0.05,
          1
        ],
        [
          0.95,
          1
        ],
        [
          1,
          0
        ]
      ],
      ""pulse"": [
        0.08,
        0.08
      ],
      ""pulseDepth"": 0.7,
      ""shape"": ""glow"",
      ""colors"": [
        ""#7FB8FF""
      ]
    }
  ]
}";

        public const string Niebla = @"{
  ""engine"": 2,
  ""name"": ""Niebla"",
  ""allowColor"": true,
  ""layers"": [
    {
      ""type"": ""particles"",
      ""count"": 1.7,
      ""angle"": [
        0,
        0
      ],
      ""max"": 12,
      ""emit"": ""area"",
      ""wrap"": true,
      ""life"": [
        90,
        150
      ],
      ""speed"": [
        6,
        18
      ],
      ""size"": [
        180,
        936
      ],
      ""sizeFrac"": [
        0.504,
        1.08
      ],
      ""aspect"": 2.571,
      ""alpha"": [
        0.1,
        0.22
      ],
      ""alphaOverLife"": [
        [
          0,
          0
        ],
        [
          0.05,
          1
        ],
        [
          0.95,
          1
        ],
        [
          1,
          0
        ]
      ],
      ""shape"": ""glow"",
      ""colors"": [
        ""#C8D8E8""
      ]
    },
    {
      ""type"": ""particles"",
      ""count"": 1.0,
      ""angle"": [
        180,
        180
      ],
      ""max"": 12,
      ""emit"": ""area"",
      ""wrap"": true,
      ""life"": [
        90,
        150
      ],
      ""speed"": [
        6,
        18
      ],
      ""size"": [
        180,
        936
      ],
      ""sizeFrac"": [
        0.504,
        1.08
      ],
      ""aspect"": 2.571,
      ""alpha"": [
        0.1,
        0.22
      ],
      ""alphaOverLife"": [
        [
          0,
          0
        ],
        [
          0.05,
          1
        ],
        [
          0.95,
          1
        ],
        [
          1,
          0
        ]
      ],
      ""shape"": ""glow"",
      ""colors"": [
        ""#C8D8E8""
      ]
    }
  ]
}";

        public static IReadOnlyList<(string Id, string Json)> All { get; } = new[]
        {
            ("tormenta", Tormenta),
            ("humo", Humo),
            ("confeti", Confeti),
            ("lluvia", Lluvia),
            ("nieve", Nieve),
            ("brasas", Brasas),
            ("estrellas", Estrellas),
            ("aurora", Aurora),
            ("luciernagas", Luciernagas),
            ("burbujas", Burbujas),
            ("meteoros", Meteoros),
            ("petalos", Petalos),
            ("orbes", Orbes),
            ("niebla", Niebla),
        };

        /// <summary>Los 11 efectos clásicos recreados con el motor v2, en el orden de la pantalla de configuración.</summary>
        public static IReadOnlyList<(string Id, string Json)> Classics { get; } = new[]
        {
            ("lluvia", Lluvia),
            ("brasas", Brasas),
            ("nieve", Nieve),
            ("aurora", Aurora),
            ("estrellas", Estrellas),
            ("luciernagas", Luciernagas),
            ("burbujas", Burbujas),
            ("meteoros", Meteoros),
            ("petalos", Petalos),
            ("orbes", Orbes),
            ("niebla", Niebla),
        };
    }
}
