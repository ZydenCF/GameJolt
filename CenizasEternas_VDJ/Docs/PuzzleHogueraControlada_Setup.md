# Puzzle "Hoguera Controlada" — Guía de implementación en escena

> **Para:** diseño de niveles · **Rama:** DEV · **Última actualización:** 2026-07-11
> No hace falta tocar código. Todo se arma arrastrando prefabs y asignando campos en el Inspector.

---

## 1. Cómo funciona el puzzle (lo que vive el jugador)

1. En la zona hay **una hoguera encendida** y **3 hogueras apagadas**.
2. El jugador agarra "el fuego" de la hoguera encendida con telekinesis (apuntar + click, como cualquier objeto agarrable).
3. Al **lanzarlo**, el fuego se vuelve un misil guiado: la cámara lo sigue y el mouse / stick derecho curva su vuelo. El personaje queda congelado **e invulnerable** mientras tanto.
4. Hay que pasar el fuego por las **3 hogueras apagadas en un mismo vuelo** para encenderlas.
5. **Fallo** (chocar contra una pared/suelo **o** quedarse sin magia): el fuego desaparece, las hogueras encendidas **se apagan**, la cámara vuelve al jugador, y el fuego **reaparece sobre la hoguera de origen** para reintentar. No se conserva progreso parcial.
6. **Éxito** (las 3 en un vuelo): el puzzle queda resuelto **permanentemente** y las plataformas desmoronables de la zona **se rearman**.

---

## 2. Qué ya está hecho

| Asset | Ubicación | Qué es |
|---|---|---|
| `TorchFirePuzzle.prefab` | `Assets/NuevosPrefabs/Puzzles/PuzzleTorch/` | **El bundle completo del puzzle, pre-cableado.** Es lo único que hay que arrastrar. |
| `TorchProjectile.prefab` | ídem | El fuego volador (ya viene dentro del bundle) |
| `PuzzleTorch.prefab` | ídem | La hoguera apagada (ya vienen 3 dentro del bundle) |
| `Plataforma desmoronable Anim.prefab` | `Assets/Prefabs/Vertical Slice/Plataformas VS/` | La plataforma desmoronable con Animator — es la que se usa para este puzzle |

El bundle ya trae conectado: las 3 antorchas ↔ manager, el proyectil ↔ manager, y el proyectil encuentra la cámara solo. **No hay que re-cablear nada de eso.**

---

## 3. Requisitos previos (verificar UNA vez antes de empezar)

- [ ] La escena tiene al jugador completo (con `TelekinesisSystem` y `MagicSystem`) y la Main Camera con `CameraController`.
- [ ] El jugador puede llegar al puzzle **con la telekinesis ya desbloqueada** (cruzó un `TelekinesisUnlockTrigger` antes en el nivel). Si no está desbloqueada, no puede agarrar el fuego.
- [ ] El clip de animación **"Armado"** de la plataforma desmoronable tiene el Animation Event `OnRespawnAnimationComplete()` al final (ya es requisito del comportamiento normal de esas plataformas — solo confirmar que sigue ahí).

---

## 4. Paso a paso

### Paso 1 — Colocar el bundle

1. Arrastrá `Assets/NuevosPrefabs/Puzzles/PuzzleTorch/TorchFirePuzzle.prefab` a la escena.
2. Mové el **root** del prefab para que quede exactamente en la **hoguera encendida** (la de origen). El fuego agarrable flota 1.2 m encima del root — ese punto es también donde **reaparece tras cada fallo**.
3. La hoguera encendida en sí es **arte de escena** (mesh + su VFX de fuego siempre prendido). No lleva ningún script: colocala vos como decorado debajo del proyectil.

### Paso 2 — Posicionar las 3 hogueras apagadas

1. Dentro del bundle están `PuzzleTorch (1)`, `(2)` y `(3)` en posiciones placeholder (x = 5, 9, 13).
2. Movélas a sus hogueras definitivas. Pueden alejarse todo lo que quieras del root — el vuelo alcanza ~200 m con la magia llena (ver tuning en §5).
3. Cada una tiene un **CapsuleCollider trigger** (radio 0.6, alto 2.5): es la zona que enciende la hoguera al pasar el fuego. Ajustá su tamaño si el brasero es más grande.
4. **Importante con el arte del brasero:** si el mesh del brasero tiene colliders sólidos, NO los pongas en una layer que esté en `Geometry Layers` del proyectil (ver Paso 4), o el fuego "morirá" al tocar el brasero en vez de encenderlo. Alternativa: dejá el trigger sobresaliendo por encima del arte.

### Paso 3 — VFX de fuego de cada hoguera

1. Abrí `PuzzleTorch.prefab` en modo Prefab (doble click) — así el cambio aplica a las 3 de una vez.
2. Adentro hay un hijo **`FireVFX`** (vacío, desactivado) y un **`TorchLight`** (luz puntual naranja): meté tu sistema de partículas de fuego como hijo de `FireVFX`.
3. El script activa/desactiva `FireVFX` y la luz automáticamente al encender/apagar. No toques los campos `Fire VFX` / `Torch Light` / `Parent Puzzle` del componente `PuzzleTorch` — ya vienen cableados.
4. **Feedback de apagado (opcional):** en la sección "Feedback de Apagado" del componente `PuzzleTorch` podés asignar `Extinguish Sound` (un AudioEventSO) y `Smoke VFX Prefab` (un prefab de partículas de humo, se instancia y autodestruye solo; `Smoke VFX Offset` controla dónde aparece). Suenan/aparecen solo cuando una hoguera encendida se apaga por un intento fallido.

### Paso 4 — Layers de fallo del proyectil

1. Seleccioná `TorchProjectile` (dentro del bundle) y mirá el componente `TorchProjectile`.
2. En **`Geometry Layers`** marcá todas las layers contra las que el fuego debe **romperse**: hoy viene `Ground`; agregá `Wall` y cualquier otra layer de paredes/geometría de tu zona.
3. Regla simple: *todo lo que esté en esas layers mata el fuego al tocarlo*. Las antorchas no (las detecta aparte), pero el arte sí, si está en esas layers.

### Paso 5 — Plataformas desmoronables

1. Colocá tus instancias de **`Plataforma desmoronable Anim`** donde va el camino que se habilita al resolver el puzzle.
2. En cada una, en el componente `CrumblingPlatformTest`, sección **"Puzzle (Opcional)"**, tildá **`Start Disarmed`** → la plataforma arranca destruida (pose final de la animación "Desarmado", sin colisiones) y NO reaparece sola.
3. Seleccioná el root del bundle (`TorchFirePuzzle`) y en el componente **`CrumblingPlatformRearmSolve`** arrastrá TODAS esas plataformas al array **`Platforms`**.
   - Este es el **único cableado manual** de todo el setup (las plataformas viven en la escena, el prefab no puede traerlas pre-conectadas).
4. Al resolverse el puzzle, cada una dispara su animación "Armado" con el parpadeo, y de ahí en más se comporta como plataforma desmoronable normal (se cae al pisarla y reaparece).

### Paso 6 — Audio (opcional)

- En el componente `TorchFirePuzzle` del root: `Solve Sound` y `Error Sound` aceptan un **AudioEventSO** (suenan al resolver / al fallar, en la posición del puzzle).
- En cada `PuzzleTorch`: `Extinguish Sound` + `Smoke VFX Prefab` para el apagado tras un fallo (ver Paso 3.4).
- En cada plataforma: `Sfx Emitter` + `Crumble Sound` / `Respawn Sound` como ya se usa en el resto del juego.

---

## 5. Parámetros de tuning

Todos en el Inspector, sin código:

| Componente | Campo | Default | Qué hace |
|---|---|---|---|
| `TorchProjectile` | Fly Speed | 20 | Velocidad de vuelo (m/s) |
| | Steering Speed | 4 | Qué tan rápido responde a la curva del mouse |
| | Mouse Sensitivity | 0.1 | Sensibilidad del mouse en vuelo |
| | Max Steering Angle | 90 | Giro máximo por segundo (evita curvas imposibles) |
| | Fly Magic Drain Rate | 10 | Magia/segundo en vuelo → con 100 de magia, **~10 s de vuelo** |
| | Camera Follow Distance / Height Offset | 4 / 0.5 | Cámara detrás del fuego |
| `TorchFirePuzzle` | Projectile Respawn Delay | 1 | Segundos hasta que el fuego reaparece tras un fallo |
| | Init On Start | ✔ | El puzzle está activo desde que carga la escena. Destildar SOLO si se activa con un `PuzzleActivatorInteractable` |
| `TelekinesisSystem` (jugador) | Hold Magic Drain Rate | 8 | Magia/segundo mientras SOSTIENE el fuego (antes de lanzar) |
| `CrumblingPlatformTest` | Start Disarmed | ✖ | Tildar en las plataformas de ESTE puzzle |

> **Nota de diseño:** la magia también se gasta sosteniendo el fuego (8/s). Si el jugador duda mucho antes de lanzar, despega con menos "combustible". El radio total del circuito de hogueras debería ser recorrible en ~8 s de vuelo para dejar margen.
>
> **No tocar** el campo `Is Solved` del manager: se marca solo al resolver.

---

## 6. Checklist de prueba en Play Mode

Probar en orden; todo esto debe cumplirse:

- [ ] **Agarrar:** apuntar al fuego (toggle de telekinesis) + click → el fuego se achica y flota en el hold point.
- [ ] **Lanzar:** click de nuevo → la cámara pasa al fuego, el personaje queda quieto (probá WASD: no debe moverse), el mouse curva el vuelo.
- [ ] **Encender:** pasar por una hoguera → VFX + luz se prenden. En la consola: `Antorcha encendida. Progreso: 1/3`.
- [ ] **Resolver:** encender las 3 en un vuelo → plataformas se rearman con parpadeo, la cámara vuelve al jugador y recupera control. Fallar después ya no las des-arma.
- [ ] **Fallo por choque:** estrellar el fuego contra una pared → hogueras encendidas se apagan, cámara vuelve, y ~1 s después el fuego reaparece sobre la hoguera de origen, re-agarrable.
- [ ] **Fallo por magia:** volar en círculos hasta vaciar la barra → mismo resultado que el choque.
- [ ] **Anti-trampa:** caminar con el fuego agarrado hasta meter el brazo en una hoguera → **NO** debe encenderse (solo cuenta en vuelo).
- [ ] **Pausa en vuelo:** Esc durante el vuelo y despausar → seguís pilotando el fuego y el personaje sigue congelado.

---

## 7. Problemas comunes

| Síntoma | Causa probable | Solución |
|---|---|---|
| No puedo agarrar el fuego | Telekinesis no desbloqueada en esa escena | Cruzar un `TelekinesisUnlockTrigger` antes, o poner uno en la zona de test |
| | El root del proyectil no está en layer `UseTelekinetik` | Revisar layer del root (el prefab ya la trae — no cambiarla) |
| La hoguera no se enciende | El fuego debe estar **en vuelo** (comportamiento correcto si estabas caminando) | Lanzarlo y pasarlo volando |
| | El trigger es muy chico o queda bajo el suelo | Agrandar/subir el CapsuleCollider del `PuzzleTorch` |
| El fuego "muere" justo al llegar a la hoguera | Colliders sólidos del arte del brasero en una layer de `Geometry Layers` | Sacar esa layer del arte o subir el trigger (ver Paso 2.4) |
| Las plataformas no se rearman al resolver | No están en el array `Platforms`, o falta tildar `Start Disarmed` | Paso 5 |
| | Falta el Animation Event `OnRespawnAnimationComplete()` en el clip "Armado" | Agregarlo al final del clip |
| Las plataformas NO aparecen destruidas al inicio | `Start Disarmed` sin tildar | Tildarlo |
| El puzzle no reacciona a nada | `Init On Start` destildado y no hay activador que llame `Init()` | Tildar `Init On Start` |
| Se me cayó el fuego al piso (se acabó la magia sosteniéndolo) | Comportamiento normal: cae con física | Se puede re-agarrar del piso. Evitar pozos/vacío pegados a la hoguera de origen |
| El fuego reaparece dentro del piso | El root del bundle quedó muy bajo | Subir el root: el punto de respawn es la posición inicial del `TorchProjectile` |

---

*Scripts involucrados (por si el equipo de código necesita tocarlos): `Assets/Scripts/Puzzles/TorchPuzzles/` (TorchProjectile, TorchFirePuzzle, PuzzleTorch, TorchProjectileHitRelay), `Assets/Scripts/Puzzles/Solves/CrumblingPlatformRearmSolve.cs`, `Assets/Scripts/Platforms/CrumblingPlatformTest.cs`.*
