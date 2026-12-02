# KUID 6.1.1 PRO  ·  instalador KUID_Setup_1.0.3.exe

Dos números: **6.1.1 PRO** es el nombre que se ve en la configuración; **1.0.3** es la versión técnica (`KUID.csproj`),
la que usa el actualizador y lleva el instalador (siempre mayor que la última publicada, 1.0.2).

## Novedades de 1.0.3
- **Colores personalizados rehechos** — pestañas de paletas (Clásicos, Mate, Neón, Perlados, Míos), muestras propias con «+»,
  la muestra en uso lleva un aro, y un hex mal escrito se marca en rojo.
- **Acabados de color y borde animado** — resplandor neón, brillo perlado y siete estilos de borde animado (30 fps, se pausan solos
  con un juego a pantalla completa o con el usuario ausente).
- **Color del marco** — nueva casilla «Usar el color del borde (Apariencia)»: cualquier estilo de marco sigue en vivo el color del borde;
  la muestra enseña siempre el color real.
- **Perfiles de rendimiento** — Ahorro: efectos a 30 fps y con el 40 % de partículas. Gaming: las partículas se retiran del todo
  (ya no se quedan congeladas) y se conserva el borde animado. Al cambiar de perfil el cambio es inmediato.

## Correcciones
- Los marcos nuevos (HUD, Neón, Rojo, Violeta, Minimalista, Cristal) ahora se ocultan del todo en modo Fantasma.
- Configuración Global ya no se abre varias veces: una sola ventana para toda la app (bandeja, tuerca y guía).

---

## 1.0.2 · KUID 6.1.0 PRO

Dos números, cada uno con su trabajo:
- **6.1.0 PRO** es el nombre que se ve en la configuración (marca de la versión).
- **1.0.2** es la versión técnica (`KUID.csproj`): la que usa el actualizador y la que lleva el instalador.
  Debe ser siempre mayor que la última publicada (1.0.1), si no el actualizador no ofrece nada.

## Qué trae respecto a la versión publicada
- **Tienda de efectos v2** — 17 efectos rehechos (latido lub-dub, lava que se funde, fuegos en dos fases, rayo al clic,
  columnas Matrix, hojas con nervadura…), buscador `Ctrl+K`, chips de categoría, visor interactivo con modo iconos.
  Los efectos instalados se guardan en el estado de la tienda (`StoreState`), ya no como archivos en Mods.
- **Efecto de borde independiente** — el borde animado ya no depende del tema (ver `LEEME_BORDE.md`).
- **Fluidez de efectos en el panel** — ritmo parejo y límite de FPS.
- **Página Efectos unificada**, panel de inicio, iconos de título, `ShortcutVault` y FX Studio ampliado.

## Para publicarla
1. Compila y prueba en Windows: `dotnet build` y `dotnet test`.
2. `powershell -ExecutionPolicy Bypass -File tools\publicar.ps1 -Version 1.0.2 -Repo bley03/KUID -Notas "Tienda v2, borde FX, fluidez."`
3. Git: `git add -A` → `git commit -m "KUID 6.1.0 PRO (1.0.2)"` → `git tag v1.0.2`.

## Limpieza antes de empaquetar o subir
- No incluir `bin/`, `obj/`, `publish/` ni `dist/` (ya están en `.gitignore`; solo hay que no meterlos en los zips).
- Mover `LEEME_BORDE.md` y `CAMBIOS_TIENDA_V2.md` a `docs/historial/` (este archivo los resume).
