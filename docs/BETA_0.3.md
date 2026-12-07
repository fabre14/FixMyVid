# Fix My Vid 0.3.0 beta 1

Esta iteración continúa la aplicación de escritorio WPF de la serie 0.2. La idea del producto es inspeccionar una biblioteca local para un dispositivo de reproducción y preparar copias compatibles, conservando el vídeo cuando sea posible y eligiendo audio y subtítulos por pista o por idioma.

## Reparaciones

- La comunicación con PowerShell usa JSON por entrada estándar y parámetros con sus tipos originales. Corrige los lotes de varios archivos, varias pistas, varios idiomas y el guardado de opciones booleanas. Las credenciales no forman parte de la línea de comandos.
- Corregido el evento de inicialización que rompía el diálogo de perfiles de audio/subtítulos, y los perfiles incorporados que no eliminaban subtítulos como indicaban sus nombres.
- Las acciones manuales se validan por las pistas presentes, incluso si el archivo ya es compatible con el perfil. La protección contra conversiones HDR/Dolby Vision sin tone mapping también se aplica a las ediciones de pistas.
- Una tarea bloquea los cambios de carpeta, dispositivo y selección. Cambiar el dispositivo, iniciar otro análisis o terminar un renombrado invalida los resultados anteriores. El cierre normal de la aplicación se bloquea mientras haya una tarea activa.
- Las conversiones presentan archivos, destinos y comandos antes de empezar. El motor vuelve a comprobar los archivos al ejecutar; una salida existente recibe otro nombre y no se sobrescribe.
- Las acciones sobre una selección analizan únicamente esos archivos, evitando recorridos completos de la biblioteca por cada operación.
- La cancelación de FFmpeg se comprueba mientras se espera su salida de progreso. Los subtítulos se procesan en archivos temporales, se validan con FFprobe y se publican al finalizar; los temporales se limpian al fallar o cancelar.

## Interfaz

Paleta grafito/oliva con acento ámbar, bordes discretos, acciones separadas de la selección, búsqueda por nombre, selección de archivos visibles o temporada, inspector con desplazamiento y copia del estado para diagnosticar errores. Se conserva el idioma de interfaz mayoritariamente inglés de la última versión; no se ha hecho una traducción completa.

## Abrir y compilar

Abrir `Abrir_FixMyVid.cmd` en la carpeta principal después de compilar. Requiere .NET 8 Desktop Runtime y FFmpeg/FFprobe. Las rutas se configuran en Settings.

```powershell
.\scripts/Compilar_FixMyVid.ps1
dotnet run --project tests/FixMyVid.Smoke -c Release -- .
.\scripts/Crear_Instalador.ps1 -FrameworkDependent
```

La compilación principal actualiza el ejecutable de escritorio sin depender de Node ni del dashboard histórico. `-IncludeCompanions` reconstruye además los componentes opcionales de navegador.

## Verificación y límites

Las pruebas usan vídeos sintéticos en `tests/artifacts`, que está excluido de Git. Comprueban las 13 ventanas mediante construcción y renderizado WPF, selección y búsqueda, bloqueo de tareas, transporte Unicode/tipos, análisis, vista previa, remux por lote, pistas exactas, idiomas, inserción/extracción SRT, conversión AC3/H.264, fallo por subtítulos inválidos, cancelación antes y durante la codificación, limpieza de temporales, archivos corruptos y conservación binaria del original. FFprobe comprueba las salidas y las pistas retenidas.

El renderizado automatizado no sustituye una prueba manual prolongada en equipos y escalas de pantalla distintos. No se han validado aquí los servicios online con credenciales, bibliotecas grandes en discos de red, todos los formatos de subtítulos ni la reproducción en televisores físicos. El dashboard y launcher históricos no son el objetivo de esta beta. Esta nota describe beta 1. Desde beta 3 existe un flujo explícito de [HDR10 a SDR](HDR10_SDR.md); Dolby Vision y las conversiones HDR sin tone mapping siguen bloqueadas. No hay OCR de subtítulos de imagen.
