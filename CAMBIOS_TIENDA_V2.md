# Tienda de efectos v2 — qué cambió

Descomprime este zip **encima de la carpeta del proyecto** (mismas rutas) y compila.

## Archivos
- `KUID.Fx.Core/FxRecipe.cs` — formas nuevas (Leaf, Crystal, Blob), superficie Vignette y campos opcionales de capa:
  TailLength, GridSnapX, DeathLayer/Count (x2), DeathAtApex, KillAtFloor, KillAtCeiling, ApexMin/Max, Buoyancy,
  BeatPeriod/BeatGap, ShedLayer/Rate, ClickKillRadius y `ClickBolt` en superficies. Todo con valor por defecto = comportamiento anterior.
- `KUID.Fx.Core/FxSimulation.cs` — latido lub-dub, muerte con descendencia, suelo con profundidad, apogeo balístico,
  chispas que sueltan las partículas, color único por explosión, clic que revienta burbujas, registro del último clic.
- `KUID.Fx.Runtime/FxRenderFrame.cs` — pasa al renderer TailLength y el último clic.
- `Views/FxRenderer/FxRenderVisual.cs` — dibujo de hojas con nervadura, pétalos lágrima con giro 3D, cristales de hielo,
  manchas de lava que se funden, columnas Matrix con cabeza y cola, burbujas con reflejo, cabeza brillante en gotas,
  viñeta, flash del cielo, rayo de clic con ramas, rayos verticales en la aurora.
- `Services/Fx/FxStoreRecipes.cs` — rehechas: tormenta, hojas de otoño, latido, lámpara de lava, escarcha, fuegos artificiales.
- `Services/Fx/FxEpicStyle.cs` + `FxLegacyRecipeFactory.cs` — mejorados los otros 11 efectos.
- `Services/StoreCatalog.cs` — categorías, filtro «Interactivos» y descripciones nuevas.
- `Views/StorePanel.cs` — tienda rediseñada (contador, buscador Ctrl+K, chips, estados, glow reactivo, visor con modo iconos).
- `Views/GlobalSettingsWindow.NewDesign.cs` — Ctrl+K enfoca el buscador de la tienda cuando esa página está abierta.
- `KUID.Tests/StoreV2Tests.cs` — pruebas nuevas.

## Ojo
- Los efectos que ya tenías **instalados** guardan su receta antigua en `Mods/tienda_*.kuid`: quítalos y vuelve a instalarlos para ver la versión nueva.
- Los tests xUnit no los pude ejecutar aquí (sin NuGet); sí compilé y simulé el motor y el renderer con .NET 8.
