# Formato de efectos — motor v2

Un efecto es un archivo JSON que combina **capas**. No contiene código: solo datos, que KUID valida y acota antes de usarlos.
Ejemplos listos para copiar en `tools/fx/` (`tormenta.json`, `humo.json`, `confeti.json`).

```json
{
  "engine": 2,
  "name": "Mi efecto",
  "layers": [ { "type": "particles", "...": "..." }, { "type": "bolt", "...": "..." } ]
}
```

- `engine` es obligatorio y debe valer **2**.
- `allowColor` (opcional, `true` / `false`, por defecto `false`): si es `true`, el **color que el usuario elija en el panel** sustituye todos los colores del efecto. Déjalo en `false` en los efectos multicolor (confeti, tormenta…) para que no se aplasten a un solo tono.
- `behind` (opcional, `true` / `false`): `true` dibuja el efecto **detrás** de los iconos y el título (fondos como niebla o humo); por defecto va por encima.
- Máximo **6 capas** por efecto y **600 partículas** en total (si te pasas, se reducen en proporción).
- Los nombres de propiedad no distinguen mayúsculas. Las propiedades desconocidas se ignoran.
- Una capa con un valor de tipo equivocado (por ejemplo, `"rate": "mucho"`) o de tipo desconocido se **omite**; el resto del efecto sigue funcionando.
- Los números fuera de rango se **acotan** (no dan error).

## Convenciones

| Idea | Significado |
|---|---|
| `[a, b]` | Intervalo: cada partícula elige un valor al azar entre `a` y `b`. Un número solo (`3`) equivale a `[3, 3]`. |
| Ángulos | En grados. **0° = derecha, 90° = abajo, 180° = izquierda, 270° = arriba.** |
| Distancias y velocidades | En píxeles y píxeles por segundo. |
| `size` | Diámetro en píxeles (círculo, brillo, anillo, estrella, cuadrado). En `streak` es el **grosor** y el largo es `size × stretch`. |
| Colores | `"#RRGGBB"` o `"#RGB"`. |
| Curvas (`...OverLife`) | Cómo cambia un valor a lo largo de la vida de la partícula (0 = nace, 1 = muere). Lista de números repartidos a partes iguales (`[0, 1, 0]` = aparece y se va) o de pares `[t, valor]` (`[[0, 1], [0.5, 3], [1, 0]]`). Hasta 8 puntos. |

## Capa `particles`

| Propiedad | Por defecto | Rango | Qué hace |
|---|---|---|---|
| `max` | 100 | 1 – 300 | Tope de partículas vivas a la vez en esta capa. |
| `rate` | 30 | 0 – 400 | **Modo goteo:** partículas nuevas por segundo (se multiplica por la densidad del usuario). |
| `count` | 0 | 0 – 400 | **Modo población** (si es mayor que 0 sustituye a `rate`): partículas simultáneas con densidad 1 en un panel de referencia de 500 × 400. Se escala con el área del panel (de 0,1 a 4 veces) y con la densidad; se mantiene constante (al morir una, nace otra) y al empezar ya está todo lleno, repartido por el panel. Ideal para nieve, estrellas, niebla… |
| `prewarm` | 0 | 0 – 10 | Segundos que se simulan por adelantado, para que el efecto ya esté «lleno» al aparecer. |
| `emit` | `area` | `area`, `top`, `bottom`, `left`, `right`, `point` | De dónde nacen. Los de borde nacen justo fuera. |
| `emitX`, `emitY` | 0.5 | 0 – 1 | Posición del emisor `point` (fracción del panel). |
| `emitRadius` | 0 | 0 – 400 | Radio de dispersión del emisor `point`. |
| `life` | [2, 4] | 0.05 – 600 | Segundos de vida. Para efectos «permanentes» (estrellas, niebla), pon una vida larga y `alphaOverLife` con fundido suave al principio y al final. |
| `speed` | [20, 60] | 0 – 800 | Velocidad inicial. |
| `angle` | [0, 360] | −720 – 720 | Dirección inicial. |
| `gravity` | 0 | −600 – 600 | Aceleración vertical (positiva cae, negativa sube). |
| `wind` | 0 | −300 – 300 | Aceleración horizontal propia del efecto. |
| `windInfluence` | 60 | 0 – 400 | Cuánto empuja el **viento que el usuario elige en el panel** a esta capa, en px/s con el viento al máximo. Desplaza sin acelerar (la lluvia: 140; los pétalos: 40). |
| `drag` | 0 | 0 – 5 | Rozamiento: frena la partícula. |
| `turbulence` | 0 | 0 – 200 | Vaivén lateral. |
| `turbulenceFreq` | 1 | 0.1 – 10 | Rapidez del vaivén (veces por segundo). |
| `wrap` | false | true / false | Al salir por un lado, reaparece por el contrario en vez de morir. |
| `spin` | [0, 0] | −720 – 720 | Giro en grados por segundo. |
| `alignToVelocity` | false | true / false | La partícula apunta hacia donde se mueve (útil con `streak`). |
| `size` | [2, 4] | 0.5 – 1000 | Tamaño en píxeles. |
| `sizeFrac` | [0, 0] | 0 – 2 | Si no es [0, 0], el tamaño pasa a ser esta **fracción del ancho del panel**, acotada por `size` (que entonces actúa de mínimo y máximo). Para manchas de niebla que se adapten al panel. |
| `aspect` | 1 | 0.2 – 6 | Ancho / alto de las formas redondas (`circle`, `glow`, `ring`, `bubble`): 1 = redondo, 2.5 = elipse alargada. |
| `sizeOverLife` | 1 | 0 – 10 | Multiplicador del tamaño durante la vida. |
| `alpha` | [0.6, 1] | 0 – 1 | Opacidad inicial. |
| `alphaOverLife` | `[0, 1, 0]`* | 0 – 1 | Multiplicador de opacidad durante la vida. |
| `colors` | `["#FFFFFF"]` | hasta 5 | Cada partícula elige uno. |
| `colorTo` | — | — | Color hacia el que se transforma al morir. |
| `shape` | `circle` | `circle`, `glow`, `streak`, `square`, `star`, `petal`, `ring`, `bubble` | Forma de dibujo (`bubble` = aro con un destello de luz). Una forma desconocida se dibuja como `circle`. |
| `stretch` | 0 | 0 – 30 | Largo de la estela: `size × stretch` (para `streak`). |
| `tail` | false | true / false | En `streak`, la estela se desvanece hacia atrás (meteoros, cometas). Cuesta algo más de dibujo: úsalo con pocas partículas. |
| `halo` | 0 | 0 – 12 | Halo suave detrás de cada partícula, en múltiplos de su tamaño (brasas, luciérnagas, estrellas). 0 = sin halo. |
| `haloAlpha` | 0.35 | 0 – 1 | Opacidad del halo respecto a la de la partícula. |
| `swing` | 0 | 0 – 180 | Balanceo de la rotación, en grados (±), a la frecuencia de `turbulenceFreq`. Para pétalos y hojas. |
| `pulse` | [0, 0] | 0 – 10 | Parpadeo del brillo, en veces por segundo (cada partícula elige su ritmo). [0, 0] = sin parpadeo. |
| `pulseDepth` | 0.4 | 0 – 1 | Cuánto baja el brillo en lo más bajo del parpadeo (0 = nada, 1 = se apaga). |

\* El valor por defecto de `alphaOverLife` aparece en 15 % de la vida y se desvanece al final.

## Capa `bolt` (rayos)

Descargas ramificadas que caen desde el borde superior, con un destello opcional de todo el panel.

| Propiedad | Por defecto | Rango | Qué hace |
|---|---|---|---|
| `interval` | [2, 6] | 0.2 – 60 | Segundos entre rayos (la densidad del usuario los hace más o menos frecuentes). |
| `life` | [0.15, 0.35] | 0.05 – 2 | Segundos que dura cada rayo. |
| `segments` | 12 | 4 – 24 | Quiebros del tronco. |
| `jitter` | 0.12 | 0.02 – 0.4 | Cuánto se desvía en cada quiebro. |
| `branchChance` | 0.25 | 0 – 0.6 | Probabilidad de ramificar en cada quiebro. |
| `maxBranches` | 4 | 0 – 8 | Ramas como máximo por rayo. |
| `width` | 2 | 0.5 – 8 | Grosor. |
| `color` | `#D6E8FF` | — | Color del rayo y del destello. |
| `flash` | 0.25 | 0 – 0.8 | Intensidad del destello de pantalla. |
| `originX` | [0.15, 0.85] | 0 – 1 | Dónde nace, arriba (fracción del ancho). |
| `reach` | [0.55, 0.95] | 0.3 – 1 | Hasta dónde baja (fracción del alto). |
| `drift` | 0.15 | 0 – 0.5 | Cuánto se desplaza hacia un lado al bajar. |

## Capa `curtain` (cortinas de aurora)

Bandas anchas y suaves que ondulan despacio, con degradado vertical y unos rayos difusos encima. Con **un solo color** en `colors`,
las cortinas alternan ese color y otro con el matiz girado 55°; con **varios**, cada cortina usa el suyo por orden.
Las cortinas solo existen como fondo: se dibujan por debajo de las partículas.

| Propiedad | Por defecto | Rango | Qué hace |
|---|---|---|---|
| `count` | 4 | 1 – 6 | Cortinas con densidad 1. Menos densidad, menos cortinas (siempre se ve al menos una; con densidad 0, ninguna). |
| `baseY` | [0.55, 0.85] | 0.1 – 1 | Altura de la base (fracción del alto del panel). |
| `height` | [0.50, 0.85] | 0.1 – 1 | Alto de la cortina (fracción del alto del panel). |
| `amplitude` | [8, 22] | 0 – 80 | Amplitud de la onda en píxeles. |
| `waveSpeed` | [0.25, 0.6] | 0.05 – 3 | Velocidad de la onda; el sentido se sortea. |
| `alpha` | [0.40, 0.65] | 0 – 1 | Opacidad. |
| `colors` | `["#3DFFB0"]` | hasta 5 | Colores (ver arriba). |
| `rays` | true | true / false | Dibuja los rayos difusos sobre cada cortina. |

Mira `tools/fx/aurora.json`: reproduce la aurora clásica con una sola capa.

## Orden de dibujo

Destello → cortinas → partículas (en el orden de las capas) → rayos.

## Recetas rápidas

- **Lluvia:** `emit: top`, `angle: [80, 100]`, `speed: [500, 700]`, `shape: streak`, `stretch: 9`, `alignToVelocity: true`.
- **Humo:** `emit: bottom`, `angle: [255, 285]`, `gravity: −8`, `drag: 0.2`, `turbulence: 28`, `shape: glow`, `sizeOverLife: [0.5, 1.6]`.
- **Confeti:** `emit: top`, `gravity: 60`, `drag: 0.5`, `spin: [−360, 360]`, `shape: square`, varios `colors`.
- **Cielo estrellado:** `emit: area`, `life: [40, 60]`, `speed: [0.5, 2]`, `pulse: [0.8, 2.5]`, `pulseDepth: 0.7`, `behind: true` (mira `tools/fx/estrellas.json`).
- **Meteoros:** `emit: top`, `angle: [28, 42]`, `speed: [380, 640]`, `shape: streak`, `tail: true`, `alignToVelocity: true` (mira `tools/fx/meteoros.json`).
- **Polvo flotante:** `emit: area`, `speed: [3, 10]`, `wrap: true`, `life: [20, 30]`, `alpha: [0.2, 0.4]`.
- **Fuegos artificiales:** (próximamente: partículas que al morir sueltan otras).

## Los 11 clásicos

`tools/fx/` incluye los 11 efectos clásicos de KUID recreados con este formato: `lluvia`, `brasas`, `nieve`, `aurora`, `estrellas`, `luciernagas`,
`burbujas`, `meteoros`, `petalos`, `orbes` y `niebla`. Reproducen la cantidad de elementos, los tamaños, las velocidades, el balanceo y el viento
del motor antiguo. Sirven también de ejemplos para aprender el formato.

## Cómo probar un efecto

1. Copia el archivo a la carpeta **Mods** de KUID (Configuración → Mods → «Abrir carpeta Mods») con la extensión `.kuid`
   (por ejemplo `tormenta.json` → `tormenta.kuid`). Los de `tools/fx/` ya vienen en las dos extensiones.
2. En Configuración → Tema y Colores → Animaciones, elige «📦 tormenta».
3. Si algo no se ve, mira el registro de KUID: indica si el efecto no es válido o si se omitió alguna capa.

Los ajustes del usuario siguen funcionando sobre los efectos v2: velocidad, densidad, brillo, tamaño y viento. El **color** del panel,
si lo eliges, sustituye todos los colores del efecto.
