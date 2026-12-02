# Correcciones (para 1.0.3)

1. **Modo Fantasma con los marcos nuevos** (Futurista HUD, Neón cian, Rojo agresivo, Violeta, Minimalista, Cristal):
   el marco es hermano de `MainBorder` en el Grid y no heredaba su opacidad, así que seguía visible en reposo.
   Ahora se atenúa y se revela a la vez que el panel (`FadeFrameWithRest`), y un marco creado o cambiado en pleno reposo nace atenuado (`SyncFrameWithRestState`).
2. **Configuración Global se abría varias veces**: cada tuerca de panel guardaba su propia ventana y la bandeja abría otra (modal).
   Ahora hay una sola ventana en toda la app (`FenceManager.OpenGlobalSettings`): si ya está abierta se trae al frente.
