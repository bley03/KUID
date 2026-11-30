# Efecto de borde independiente — se suma a tu proyecto actualizado (Tienda V2 incluida)

Descomprime este zip ENCIMA de la carpeta del proyecto (mismas rutas) y compila. Solo toca 12 archivos y no pisa nada de la Tienda V2.

Nuevos: KUID.Fx.Core/FxBorderSettings.cs, Views/GlobalSettingsWindow.BorderFx.cs, KUID.Tests/FxBorderRecipesTests.cs
Modificados: FenceModels.cs, FenceEffectInheritance.cs, FxEpicStyle.cs (solo se quitaron 5 bordes que eran del tema),
FxPanelEffectService.cs, FencePanel.xaml, FencePanel.xaml.cs, GlobalSettingsWindow.Handlers.cs, GlobalSettingsWindow.xaml, GlobalSettingsWindow.xaml.cs

## Fluidez de los efectos en el panel
Servicios: FxRuntimeHostService.cs (ritmo parejo y límite de FPS), FxPanelEffectService.cs, App.xaml.cs, Views/GlobalSettingsWindow.Behavior.cs, KUID.Tests/FxRuntimeHostServiceTests.cs
