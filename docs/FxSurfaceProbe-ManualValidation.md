# KUID FX Surface Probe — validación manual

> Estado: retirado del producto al cambiar el alcance de KUID FX a Panel FX. La implementación de `DesktopSurfaceProbeService` y `DesktopSurfaceProbeWindow` se eliminó; los resultados siguientes se conservan como evidencia histórica y ya no describen una función disponible en KUID.

Fecha de documentación: 2026-11-28  
Alcance histórico: host experimental `DesktopSurfaceProbeService` de KUID BETA. Los resultados de la tabla fueron comunicados como comprobados manualmente en Windows.

## Resultados manuales comunicados

| Prueba | Resultado |
| --- | --- |
| Inicio con `KUID_FX_SURFACE_PROBE=1` | KUID inicia correctamente. |
| Superficie en el escritorio | La cruz diagnóstica aparece sobre el escritorio. |
| Interacción con iconos | Los iconos del escritorio siguen siendo interactivos. |
| Ventanas normales | Aparecen delante de la superficie. |
| Minimizar y restaurar ventanas | La superficie conserva el comportamiento observado. |
| Peek | Los paneles de KUID se elevan correctamente; la superficie no interfiere. |
| Inicio sin variable de entorno desde Visual Studio | KUID funciona normalmente y la cruz no aparece. |
| Cierre de KUID | La cruz desaparece completamente. |

Estos resultados validan el comportamiento observado en esa configuración. No demuestran todavía la compatibilidad con todos los monitores, escalas DPI, cambios de topología ni ciclos de suspensión.

## Observación manual: cambios de resolución y posición de paneles

En pruebas posteriores, el monitor normalmente usado a 1920 × 1080 se cambió entre varias resoluciones. Se comunicó que la cruz diagnóstica parecía cambiar de tamaño y desplazarse ligeramente en vertical, aunque permanecía cerca del centro. También se observó que un panel de KUID podía quedar descentrado y requerir reposicionamiento manual.

Esta observación visual está confirmada por la prueba manual comunicada. La causa no está confirmada: no se adjuntaron snapshots de bounds/DPI de esas resoluciones para correlacionar con el cambio visible.

### Hallazgos del código: host experimental

- `ProbePattern.OnRender()` calcula el centro como `(ActualWidth / 2, ActualHeight / 2)`. `ActualWidth`, `ActualHeight`, las separaciones de 24 y los brazos de 12 son unidades lógicas WPF (DIP), no píxeles físicos. Los círculos tienen radio 5 DIP.
- `DesktopSurfaceProbeWindow` inicializa `Left`, `Top`, `Width` y `Height` dividiendo los bounds físicos por `MonitorInfo.DpiScale`. Antes de `Show()`, reaplica la posición y el tamaño con `SetWindowPos` y los bounds físicos, usando `SWP_NOZORDER | SWP_NOACTIVATE`.
- El hook registra `WM_DPICHANGED` y los DPI recibidos, pero no marca el mensaje como procesado; WPF conserva su tratamiento predeterminado. El servicio vuelve a enumerar monitores al recibir `EnvironmentChanged` y recrea una superficie si cambian el dispositivo, los bounds o `DpiScale`.
- Con DPI constante, los trazos dibujados con tamaño fijo en DIP deberían conservar aproximadamente el mismo tamaño en píxeles aunque cambie la resolución. Sin embargo, ocupan una proporción mayor de una pantalla de menor resolución, por lo que pueden parecer más grandes. Si cambia el DPI, el tamaño físico esperado de los trazos también cambia con la escala.
- El centro WPF es el centro del contenido medido. Que corresponda con el centro físico del monitor depende de que el rectángulo real del HWND coincida con el `target` físico y de cómo WPF procese las propiedades DIP y `WM_DPICHANGED` durante/después de `Show()`.

### Hallazgos del código: paneles de KUID

- `FenceManager.OnDesktopEnvironmentChanged()` envía Fence y grupos a `PlacementService.ReconcileAll()` tras los cambios de entorno. Después vuelve a asentar esas ventanas en la capa de escritorio.
- `PlacementService` consulta y mueve rectángulos Win32 mediante `GetWindowRect` y `SetWindowPos`, tratando esos rectángulos como píxeles físicos. `SetWindowPos` no solicita cambiar el orden Z ni activar la ventana.
- `ScreenPlacement.Capture()` guarda la posición relativa de la esquina superior izquierda (`RelX`, `RelY`) respecto al tamaño del monitor. `ResolveFromAnchor()` aplica esas proporciones a la nueva geometría y conserva el ancho y alto actuales del panel. `EnsureVisible()` puede ajustar la posición para mantenerlo accesible.
- Por diseño, conservar la proporción de la esquina superior izquierda no garantiza conservar el centrado del panel cuando cambia la resolución. El panel descentrado puede ser resultado de esta regla, sin que ello pruebe un error de coordenadas.

### Estado de evidencia

**Confirmado manualmente:** en la configuración probada, cambiar resoluciones coincide con un cambio visual aparente en tamaño/posición de la cruz y con paneles que pueden quedar descentrados.

**Explicación probable:** el tamaño relativo de la cruz puede variar aunque sus dimensiones en píxeles se mantengan, porque el dibujo usa DIP fijos; el panel puede perder el centrado porque la persistencia ancla su esquina superior izquierda y conserva sus dimensiones.

**Pendiente de verificar:** DPI antes/después, `target` versus `bounds` reales del HWND en cada resolución, tamaño físico de la cruz, si WPF desplaza/redimensiona la superficie durante `Show()` o `WM_DPICHANGED`, y rectángulos de panel antes/después del reajuste. La prueba reportada por sí sola no confirma una conversión incorrecta.

## Pruebas pendientes

- Crear, desconectar y reconectar monitores mientras KUID está en ejecución.
- Repetir cambios de resolución/escala DPI con snapshots y mediciones comparables; la variación visual ya fue observada, pero su causa sigue pendiente.
- Probar monitores con coordenadas negativas y escalas distintas.
- Suspender y reanudar Windows, y reiniciar Explorer; confirmar que la reconciliación no duplica HWND ni deja superficies obsoletas.
- Repetir habilitación y cierre en varias sesiones; revisar que el registro muestre una creación y una liberación por monitor.
- Inyectar o simular fallos de creación/cierre antes de considerar robusto el ciclo de recuperación.

## Revisión del ciclo de vida

- `DesktopSurfaceProbeService.StartIfEnabled()` está protegido por `_started`; solo se activa con el valor exacto `1` de la variable de entorno. Se suscribe a `DesktopEnvironmentWatcher.EnvironmentChanged` una vez.
- `Reconcile()` enumera monitores y mantiene un diccionario por nombre de dispositivo. Las superficies con igual dispositivo, bounds y escala DPI se conservan; las demás se cierran y recrean. Esto evita volver a presentar ventanas sin necesidad.
- El watcher ya entrega `EnvironmentChanged` en el hilo de interfaz y agrupa avisos con debounce. El servicio no crea timers propios.
- `Stop()` desuscribe el evento, cierra las ventanas registradas y vacía el diccionario. Se invoca desde el cierre explícito de `FenceManager.ExitCore()` y desde `App.Application_Exit` como respaldo.
- `DesktopSurfaceProbeWindow` fuerza la creación del HWND antes de `Show()`, instala el hook en `SourceInitialized`, y retira el hook en `Closed`. El cierre de WPF libera el HWND; el resultado manual de desaparición de la cruz es consistente con ello.
- No se observaron duplicados en los resultados comunicados. El código evita duplicados por `DeviceName`, aunque falta probar reconciliaciones repetidas con cambios reales de topología.

## Riesgos observados en el código

1. **Fallo entre creación y registro.** `Reconcile()` llama a `PrepareHandle()` antes de insertar la ventana en `_surfaces`. Si una excepción sucede después de crear el HWND y antes de insertarlo, el `catch` no tiene una referencia registrada que cerrar. Las llamadas actuales suelen completar en Windows, pero la ruta de fallo no garantiza liberar esa ventana local.
2. **Fallo durante cierre.** `CloseSurface()` elimina primero la entrada del diccionario y luego llama a `Close()`. Si `Close()` falla, el servicio registra el error, pero ya no conserva una referencia para reintentar la liberación.
3. **Identificadores de monitor duplicados o vacíos.** `ToDictionary()` asume que cada `DeviceName` es único. Una enumeración anómala podría abortar la reconciliación; el inicio captura el error y se detiene, mientras que el watcher captura excepciones de sus suscriptores.
4. **DPI y bounds.** Las propiedades WPF reciben bounds físicos divididos por la escala consultada, y luego se aplica el rectángulo físico con `SetWindowPos`. WPF/Windows todavía puede ajustar la geometría durante `Show()` o `WM_DPICHANGED`; las observaciones visuales disponibles no incluyen snapshots suficientes para comprobarlo.
5. **Cierre de respaldo.** `App.Application_Exit` invoca `Stop()` sin un `try/catch` externo. Las liberaciones individuales se capturan en `CloseSurface()` y la desuscripción también está protegida, pero una excepción inesperada en la enumeración o finalización del servicio podría escapar del handler.

## Recomendación

Mantener el comportamiento validado y ejecutar primero las pruebas pendientes de topología y DPI, revisando los logs por monitor. Antes de ampliar el uso del host, revisar conjuntamente las dos rutas de fallo de creación/cierre descritas arriba y decidir si ameritan una corrección acotada. Este informe no cambia código ni afirma que el Z-order o el DPI estén resueltos en todas las configuraciones.
