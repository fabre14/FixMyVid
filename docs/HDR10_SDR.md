# HDR10 que se ve apagado: convertir una copia a SDR

Disponible desde **0.3.0-beta.3**, integrado en **Fix compatibility** y ampliado con HEVC Main10 en **0.3.0-beta.4**.

## Uso

1. Analiza la carpeta y marca el vídeo HDR10.
2. Pulsa **Fix compatibility**. El botón está disponible para HDR10 aunque el análisis diga «Compatible» y no recomiende una corrección automática. También puedes usar **Choose conversion…**.
3. Se propone **HDR10 to SDR — HEVC 10-bit, keep resolution / 4K**: mantiene resolución, frecuencia y salida de 10 bits. Requiere que el reproductor acepte HEVC Main10. La alternativa **HDR10 to SDR — H.264, keep resolution / 4K** produce H.264 de 8 bits.
4. Pulsa **Continue**, revisa la salida y pulsa **Start conversion**.
5. Reproduce el archivo `_fixed.mkv` por Plex o USB. El original permanece intacto.

La alternativa **HDR10 to SDR — H.264, fit to 1080p** reduce la imagen para que quepa en 1920×1080, conserva la proporción y no amplía vídeos pequeños. Sirve cuando el reproductor tiene problemas con H.264 en 4K. Sin el modelo exacto de TV no se puede garantizar la reproducción directa de todas las resoluciones, frecuencias, bitrates o pistas de subtítulos.

El diálogo oculta las conversiones H.264 sin corrección de color cuando la selección contiene HDR. Para un lote mezclado, las opciones HDR indican cuántos HDR10 se procesarán; el resto permanece intacto. Las acciones de pistas y contenedor siguen disponibles y copian el vídeo original. El editor de pistas no hace tone mapping: utiliza Fix compatibility para corregir el color, y edita después las pistas de la copia si lo necesitas.

Este flujo admite HDR10 PQ/BT.2020; no convierte Dolby Vision ni HLG y rechaza metadatos de color incompletos. No ofrece conversión universal entre perfiles HDR. Remux conserva el HDR y la calidad del vídeo exactamente, pero no cambia el brillo ni corrige colores apagados.

## Resultado

- Vídeo SDR BT.709 dentro de MKV, rango limitado: HEVC Main10 de 10 bits o H.264 High de 8 bits según la opción.
- Resolución y frecuencia originales en la opción 4K; la opción 1080p reduce solo el tamaño.
- Todas las pistas de audio convertidas a AC3, conservando hasta seis canales y reduciendo las de más canales a 5.1. No se fuerza audio mono/estéreo a seis canales.
- Pistas de subtítulos, adjuntos y capítulos conservados. Su compatibilidad depende del reproductor; los subtítulos de imagen pueden seguir necesitando transcodificación en Plex.
- Copia nueva con nombre disponible; no se sobrescribe el original. Cancelación y limpieza de temporales compartidas con las demás conversiones.

Es una recodificación completa por CPU (CRF 18, preset medium), con los límites de recursos aplicados también a los trabajadores de x265. Una película 4K puede tardar bastante; el tamaño depende del contenido y del codec. No es sin pérdidas. La transformación reduce el rango dinámico HDR para producir SDR; no conserva la presentación HDR original. La apariencia final necesita comprobarse en la pantalla real, especialmente si el origen tiene metadatos incorrectos o el problema está en la configuración del reproductor.

## Componentes necesarios

Se ha comprobado que el FFmpeg configurado en este equipo ya incluye **zscale, tonemap, libx264, libx265 y AC3**. No hace falta instalar otro programa ni plugins para estas opciones. El programa comprueba el encoder requerido antes de crear salidas; otro equipo necesita un FFmpeg que incluya estos componentes y FFprobe.

Este equipo también tiene una RTX 3080 Ti y FFmpeg anuncia libplacebo y NVENC. Son vías posibles para aceleración y otros tratamientos HDR, pero no se activan en este flujo: anunciar un filtro no valida cada combinación de GPU, driver y perfil Dolby Vision. La versión actual usa el flujo por CPU probado.

## Implementación y validación

Se comprueba que la fuente identifique PQ (smpte2084), BT.2020, matriz BT.2020 y rango conocido. FFmpeg debe incluir zscale, tonemap, sidedata, AC3 y el encoder elegido (libx264 o libx265). El flujo linealiza PQ a referencia de 100 nits, convierte primarias, aplica Mobius y codifica SDR BT.709 con dithering a 8 o 10 bits. El pico se obtiene de los metadatos que FFmpeg reconoce; en su ausencia FFmpeg emplea su valor de respaldo. Los metadatos HDR se eliminan después de consumirlos para el mapeo.

La salida siempre se valida con FFprobe antes de publicarse, independientemente de la opción general de validación. Se verifican codec, formato de píxel, primarias, transferencia, matriz y rango SDR.

Pruebas en `tests/FixMyVid.Smoke`: pulsación del botón principal con HDR10 «OK / NONE», diálogo y selección de archivos en lote mixto; fuente HEVC PQ/BT.2020 10-bit 3840×2160 con metadatos de mastering; conversión efectiva a HEVC Main10 4K, H.264 4K y H.264 1080p; pistas retenidas; ausencia de metadatos HDR en fotogramas decodificados; rechazo de una solicitud directa incorrecta antes de escribir salidas y conservación del original. Una muestra neutra PQ de 100 nits verifica el cambio de luminancia (aproximadamente 129 a 230 en 8 bits), para detectar una implementación que se limite a cambiar etiquetas. Las pruebas usan muestras sintéticas, no una película del usuario ni su televisor.

Referencia del procesamiento: [documentación oficial de tonemap](https://ffmpeg.org/ffmpeg-filters.html#tonemap), [zscale](https://ffmpeg.org/ffmpeg-filters.html#zscale), [sidedata](https://ffmpeg.org/ffmpeg-filters.html#sidedata_002c-asidedata), [libplacebo](https://ffmpeg.org/ffmpeg-filters.html#libplacebo) y [opciones de x265](https://x265.readthedocs.io/en/master/cli.html).
