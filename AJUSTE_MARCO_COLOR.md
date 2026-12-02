# Ajuste: color del marco y «Color del borde» de Apariencia

Causa: solo el marco Futurista HUD seguía el color del borde; Neón cian, Rojo agresivo, Violeta, Minimalista y Cristal
usaban un color fijo por estilo (`FrameKinds.Palette`), así que cambiar el borde en Apariencia no los movía, y la muestra
«Color del marco» quedaba vacía en Auto (parecía deshabilitada).

- Nuevo ajuste `PanelFrameFollowBorder` y casilla «Usar el color del borde (Apariencia)» en Marco y Título.
  Activada, cualquier estilo de marco sigue en vivo el color del borde. Prioridad: color del panel > color elegido global >
  seguir borde > color propio del estilo.
- La muestra del color del marco enseña siempre el color real (elegido, del borde o del estilo) y se actualiza al cambiar el
  estilo o el color del borde.
- Elegir un color o pulsar Auto desactiva la casilla (una sola fuente de color a la vez).
