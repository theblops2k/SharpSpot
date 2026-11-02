# SharpSpot: Cool Spot en C#

Port nativo de *Cool Spot* (Virgin Interactive, 1993, versión DOS) a C# con raylib. Es una réplica de la lógica, la física, los sprites y el comportamiento del juego original. No es un emulador.
Requiere tu propia copia de *Cool Spot* (versión DOS). Este programa no incluye los datos del juego.

## Requisitos

- Windows de 64 bits.
- .NET 10 (runtime para ejecutar el release; SDK para compilar).
- Los archivos del juego original (versión DOS de *Cool Spot*). El programa te pide la carpeta la primera vez.

## Primer inicio

1. Ejecuta el port. Si todavía no tiene los datos del juego, aparece una pantalla de arranque: presiona **Buscar juego original** (o Enter) y elige la carpeta donde tienes tu copia.
2. El programa valida la carpeta (comprueba, entre otros, `zx.bum`, `mus.bum` y los archivos `.pac`), copia sus archivos a la carpeta `Files\` junto al ejecutable y arranca el juego.

## Usar el release

1. Descomprime `SharpSpot-0.1-x64.zip` en una carpeta con permisos de escritura.
2. Ejecuta el programa y sigue los pasos de **Primer inicio**.
3. Conserva toda la carpeta junta: el `.exe` necesita las bibliotecas que lo acompañan, y la carpeta `Files\` y los archivos `.cfg` se crean a su lado.

## Controles

| Tecla | Acción |
|---|---|
| Flechas | Mover, mirar arriba / agacharse |
| Ctrl izquierdo | Disparo |
| Alt izquierdo | Salto |
| Enter / Espacio | Elegir en el menú |
| P | Pausa |
| Esc | Abandonar la partida (pide confirmación) |
| Tab | Menú de opciones (se aplican al instante) |

Las teclas se pueden redefinir desde el menú de opciones. También hay soporte de mando: se detecta el tipo (PlayStation, Microsoft o compatible) y, por defecto, el botón inferior (**A** / **CRUZ**) salta y el izquierdo (**X** / **CUADRADO**) dispara.

## Configuración

`Config.cfg` se crea solo junto al ejecutable, con formato `clave=valor`. Las opciones principales (vidas iniciales, volumen, pantalla completa, mostrar FPS, filtros de imagen, etc.) también se cambian desde el menú Tab. Si editas el archivo a mano, reinicia el juego.

## Compilar

Requiere .NET 10 SDK.

```
cd src/CoolSpotPort
dotnet build -c Release
```

Para distribuir el ejecutable, copia la carpeta de salida completa (`bin\Release\net10.0\`): el `.exe` necesita el `.dll` y el `runtimeconfig.json` junto a él.

## Velocidad y fidelidad

La lógica avanza con un paso fijo de 3/70 s (unos 23,33 pasos por segundo), igual que el bucle original basado en el temporizador a 70 Hz. El dibujo interpola entre pasos, por lo que puede renderizar a otra frecuencia (por ejemplo 60 Hz) sin cambiar la velocidad del juego.

## Créditos y fuentes

- **Cool Spot** (Virgin Interactive / Burst Studios, 1993): juego original. Este proyecto no está afiliado a sus titulares y no distribuye sus datos.
- **raylib** (zlib) y **Raylib-cs** (zlib): ventana, gráficos y entrada.
- **.NET 10** (MIT).
