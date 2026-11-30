# KUID 6.1.0 PRO  ·  instalador KUID_Setup_1.0.2.exe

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
