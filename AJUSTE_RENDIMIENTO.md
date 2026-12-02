# Ajuste: perfiles de rendimiento

Causa del «congelado»: con Gaming/Ahorro el plan ponía `Animations = false`; el servicio de efectos pausaba la instancia
(`FxPauseReason.PerformancePolicy`) pero el visual conservaba el último fotograma, y `FxThrottle` pausaba también el borde animado.
Además Desktop FX no miraba el perfil.

Nuevo en `PerformancePlan` (no cambia el constructor): `AmbientFx`, `ParticleDensity`, `FpsCap`.

| Perfil | Partículas | Fotogramas | Borde animado / acabados |
|---|---|---|---|
| Equilibrado | todas | los del usuario | sí |
| Ahorro | 40 % | 30 fps | sí |
| Gaming | se retiran (no se congelan) | 30 fps | sí (se pausa solo con un juego a pantalla completa) |

- Al cambiar de perfil la densidad se aplica a la instancia viva (`FxRuntime.SetDensity`): las sobrantes se retiran y al volver a Equilibrado se recuperan.
- Gaming vacía el visual al pausar (panel y escritorio) en vez de dejar el último fotograma.
- `FxThrottle.IdlePaused` (solo «usuario ausente») gobierna el borde animado; `FxThrottle.Paused` sigue gobernando las partículas.
- Notas de la interfaz y textos de los tres perfiles actualizados.
