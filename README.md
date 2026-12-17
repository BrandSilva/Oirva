# Oirva

**Detector de sonidos para Windows** · [Descargar Oirva.exe](https://github.com/BrandSilva/Oirva/releases/latest/download/Oirva.exe) · [Versiones](https://github.com/BrandSilva/Oirva/releases) · [Licencia MIT](LICENSE)

Oirva escucha una entrada de audio y reconoce fragmentos de grabaciones que tú eliges. Puede avisarte cuando una emisora reproduce su indicativo, cuando empieza una sintonía o cuando se repite una señal sonora en una transmisión. El reconocimiento funciona en el equipo y no guarda una grabación continua.

![Monitor de Oirva con una señal de demostración y controles de entrada y avisos](docs/monitor.png)

## Primera escucha

1. Guarda el ejecutable en una carpeta en la que tengas permiso de escritura. La edición para Windows x64 incluye el entorno de ejecución.
2. En **Sonidos**, añade un archivo WAV o MP3 de entre 1 y 120 segundos. Puedes usar hasta 12 referencias. Una secuencia distintiva de varios segundos suele dar mejores resultados que un tono uniforme.
3. En **Monitor**, selecciona el micrófono, la entrada de línea o la salida de Windows que quieres analizar. Pulsa **Iniciar escucha**.
4. Activa **Solo alerta local** y reproduce la señal por la entrada elegida. Comprueba el resultado en **Historial**. Para evaluar una grabación sin reproducirla, usa **Sonidos → Probar grabación**.
5. Configura los canales que quieras utilizar y desmarca **Solo alerta local** cuando estés listo.

## Uso diario

- **Nivel y ganancia.** El ajuste de −24 a +30 dB actúa sobre las muestras que recibe el detector. Si aparece «Saturación», reduce la ganancia. Escuchar entrada reproduce el micrófono o la línea en la salida predeterminada. Usa auriculares para evitar acoples. El audio del sistema ya se reproduce en su salida.
- **Detección.** Oirva compara picos de frecuencia y su separación temporal en ventanas de tres segundos. Las huellas proponen un fragmento. Antes de avisar, Oirva comprueba cómo cambian las frecuencias a lo largo del fragmento. El monitor indica cuántos tramos coinciden con la referencia. El porcentaje de huellas por sí solo no basta para emitir una alerta. El umbral, el mínimo de coincidencias y el intervalo de análisis se pueden ajustar. La pausa entre alertas se aplica por sonido.
- **Segundo plano.** Al cerrar la ventana, el proceso sigue disponible desde la bandeja. Para terminarlo, selecciona **Salir**. El inicio con Windows abre el monitor al iniciar sesión. La aplicación vuelve a intentar la captura si desaparece la entrada.
- **Privacidad.** El perfil y las detecciones se protegen con DPAPI para el usuario de Windows. Los audios de referencia se copian en la carpeta local de Oirva. Los avisos externos incluyen el título y los datos de la detección. El programa consulta GitHub al arrancar y cada seis horas para buscar actualizaciones.

## Avisos

| Canal | Configuración |
| --- | --- |
| Telegram | Introduce el token del bot. El destinatario inicia el chat con `/start`. Aprueba su ID desde Notificaciones. Los administradores pueden ver nombres, alias e identificadores con `/users` y consultar `/help`. |
| Discord | Guarda el webhook de un canal de Discord. |
| WhatsApp Business | Configura un token de Meta, el ID del número emisor, el destinatario internacional, el idioma y una plantilla aprobada con un parámetro de texto en el cuerpo. |

Los interruptores del monitor permiten elegir los canales de cada nueva alerta. **Solo alerta local** conserva la alarma y el registro sin distribuir la detección. Los comandos de Telegram se gestionan por separado.

## Historial

La base SQLite local conserva las detecciones entre reinicios y muestra 50 por página. Puedes borrar una entrada o vaciar el historial. Las imágenes de este repositorio usan datos de demostración.

![Historial de demostración, con controles de paginación y borrado](docs/historial.png)

## Actualización y desarrollo

Cuando haya una versión posterior, pulsa **Actualizar**. Oirva descarga el ejecutable de GitHub Releases, verifica la firma ECDSA y la versión y reinicia la aplicación. El perfil permanece en `%LOCALAPPDATA%\Oirva`.

Para compilar en Windows con el SDK de .NET 10, ejecuta desde la raíz del repositorio:

```powershell
dotnet publish .\src\Oirva.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o .\dist
.\dist\Oirva.exe --prueba
```

La prueba aislada genera una señal sintética y comprueba el detector, la ganancia y la persistencia. El informe se guarda en `%TEMP%\OirvaCheck\report.txt`. Para contribuir, revisa [la guía técnica](docs/desarrollo.md).

## Agradecimientos

Gracias a **Claude Code** por ayudarme a iniciar el proyecto y desarrollar el primer detector, y a **Codex** por ayudarme a convertirlo en una aplicación de escritorio, mejorar la captura de audio y preparar las pruebas y las actualizaciones.

Desarrollado por [BrandSilva](https://github.com/BrandSilva).
