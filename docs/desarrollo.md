# Desarrollo de Oirva

El proyecto WPF usa .NET 10, NAudio, Microsoft.Data.Sqlite.Core y el proveedor del SQLite incluido en Windows.

- Detector.cs contiene la captura WASAPI, el remuestreo a 22.050 Hz, el anillo de tres segundos y el índice de huellas. El callback entrega muestras a un búfer de dos segundos. El análisis trabaja fuera del callback. Los máximos se buscan en un vecindario de radio 10 sobre una FFT de 4096 muestras con salto de 2048. Cada máximo se empareja con hasta cuatro posteriores. Para el desplazamiento con más votos se compara la energía de 512 bandas normalizadas en cada trama. El coseno debe alcanzar 0,86 en al menos el 70 % de las tramas y la primera y la última coincidencia deben abarcar un 85 % del intervalo. Las referencias cortas usan su propia duración. Conservar la misma regla en la captura, la prueba de archivo y las pruebas automáticas.
- Playback.cs reproduce la entrada física bajo demanda. SignalPlot.cs dibuja el nivel reciente. Al ocultar la ventana se suspende el refresco visual.
- Profile.cs guarda los ajustes mediante sustitución atómica y mantiene una copia previa. La cola de mensajería admite 512 envíos en memoria. Los pendientes pueden perderse al salir. Los administradores de Telegram se asignan desde el equipo y pueden controlar la escucha y borrar el historial. Concede ese permiso solo a personas de confianza.
- Journal.cs migra el historial de versiones anteriores en una transacción y protege cada registro con DPAPI. El historial crece hasta que el usuario borra entradas.
- Updater.cs compara las versiones estables publicadas en GitHub. Cada etiqueta debe tener el formato vX.Y.Z y dos adjuntos, Oirva.exe y Oirva.exe.sig. La firma separada utiliza ECDSA, SHA-256 y formato P1363. Las distribuciones independientes deben usar su propio repositorio y su propia clave pública.
- SelfCheck.cs ejecuta una prueba aislada. Las ventanas de la prueba se solapan. Para evaluar una instalación real, contrasta grabaciones independientes, comprueba el dispositivo tras desconectarlo y revisa el consumo sostenido en el hardware de destino.

Las referencias están pensadas para reconocer fragmentos de una misma grabación. Cambios de velocidad, afinación, compresión o ruido pueden alterar los resultados. Las notificaciones dependen de la conectividad y de los permisos del proveedor.
