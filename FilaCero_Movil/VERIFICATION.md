# FilaCero Móvil · Entregable 7

**Proyecto Integrador — MEDIR**  
**8 de diciembre de 2026**, America/Hermosillo.

## Objetivo y criterios de aceptación

Comprobar la autenticación de pacientes, el ciclo de las citas, la disponibilidad del folio y QR, los recordatorios, los permisos Android y la recuperación ante fallos. Cada caso se aprueba con una comprobación ejecutada y evidencia reproducible. Las ejecuciones de xUnit y la generación de APK se informan por configuración. Las verificaciones en Android y contra la API autorizada se registran por separado.

## Entorno y alcance

- Windows x64, .NET SDK 11.0.100, MAUI 11.0.0, workload Android 37.2.29 y herramientas Android 37.0.0. SDK mínimo de la aplicación: API 24.
- xUnit en .NET 11, con los mismos archivos fuente de lógica móvil y dobles para el almacenamiento seguro, las alarmas y los fallos HTTP. La API de prueba es un servidor ASP.NET Core local en 127.0.0.1 con puerto dinámico.
- El entorno de pruebas usa exclusivamente usuarios, citas y respuestas ficticias. El APK mantiene el origen HTTPS configurado para Railway y el contrato REST con el servicio que usa PostgreSQL. Durante la verificación se usó únicamente la API local de pruebas.
- El repositorio contiene el dominio y el cliente móvil. Para probar políticas y persistencia del servicio se requiere acceso a una API autorizada y a su base de datos de pruebas.
- La consulta ADB terminó con una lista vacía. La ejecución de los APK en Android queda pendiente. [Salida ADB](evidencias/android-dispositivos-escalado.log)

## Casos automatizados

| ID | Procedimiento y resultado esperado | Resultado obtenido |
| --- | --- | --- |
| U01 | Introducir correos válidos e inválidos, nombre, teléfono, contraseña, confirmación y exceso de bytes. Las reglas deben aceptar datos válidos y señalar los errores. | Tres variantes de correo y una prueba de formulario completo con los resultados esperados. |
| S01 | Intentar iniciar sesión con roles admin, recepción y vacío. El acceso móvil debe bloquearse. | Bloqueo confirmado en las tres variantes. |
| S02 | Restaurar una sesión vencida con una clave antigua y mantener abierta otra hasta su vencimiento. El cliente debe volver al acceso y limpiar las claves. | La sesión restaurada y la abierta terminaron sin autenticar y sin folio accesible. |
| S03 | Guardar el último folio, reiniciar el estado y cambiar la identidad. El propietario debe recuperarlo en memoria y otra cuenta debe recibir una lista vacía. | Recuperación e aislamiento verificados. El cierre eliminó los datos locales simulados. |
| S04 | Recibir HTTP 401 en una solicitud autenticada. Debe enviarse Bearer por HTTPS y deben limpiarse sesión, folio y alarmas. | Cabecera, esquema, código y limpieza comprobados. |
| S05 | Consultar el perfil con un rol administrativo o una identidad diferente. El cliente debe cerrar la sesión. | Ambos perfiles se rechazaron antes de cargar las citas. |
| C01 | Cargar citas activas y eliminadas, cancelar con HTTP 204 o recibir HTTP 404 y refrescar con una respuesta atrasada. Debe desaparecer la cita afectada y su alarma, incluso al restaurar la misma sesión. | Ambos escenarios pasaron. Los registros marcados como eliminados quedaron fuera de la lista. |
| F01 | Generar el comprobante PNG de un folio conocido. Debe producir un PNG decodificable de 1440 × 1680 y el folio esperado. | El PNG abrió en SkiaSharp y se verificaron dimensiones y texto del folio calculado. |
| N01 | Programar una cita a las 10:30 de Sonora. El aviso debe fijarse a las 09:30 de Sonora, desaparecer al cancelar y vaciarse tras denegar el permiso. | El planificador simulado recibió 16:30 UTC y quedó vacío en ambos supuestos. |
| E01 | Simular timeout, pérdida de conexión, JSON inválido, HTTP 400 con cuerpo no objeto y HTTP 500. La app debe devolver errores controlados. | Las cinco variantes devolvieron los códigos esperados. El error 500 ocultó el detalle interno de prueba. |
| I01 | Ejecutar por TCP la secuencia registro → acceso → perfil → sucursales → disponibilidad → reserva → consulta de folio → cancelación → cierre. Verificar JSON, credencial Bearer, fecha, horario, rechazo de hora inválida y protección de la sesión cerrada. | El cliente móvil completó la secuencia contra el servidor de pruebas y la consulta volvió vacía tras la cancelación. |

El servidor simulado valida el contenido de solicitudes y una credencial Bearer ficticia. La comprobación criptográfica de JWT y las políticas del servidor real permanecen pendientes. El test de PNG ejecuta el generador usado por la descarga. El escaneo del contenido del QR, MediaStore y la hoja de compartir requieren ejecución en Android.

## Seguridad y permisos Android

La sesión solo admite el rol de API 'usuario', con identificador no vacío y fecha de expiración vigente. Se verifica la identidad y el rol devueltos por el perfil online. El almacenamiento en producción del cliente usa MAUI SecureStorage. Se probó la política de datos con el almacén simulado. El folio offline se asocia al ID del paciente, se excluyen datos de triaje y se limpia al cerrar sesión o vencer. La URL pública exige HTTPS y se desactivaron las redirecciones automáticas del cliente HTTP. Se configuró Android para bloquear tráfico en claro y copias de seguridad en ambas configuraciones.

El manifiesto declara Internet, notificaciones, recepción de arranque y solicitud de alarmas exactas. Para Android con permiso de notificaciones denegado, la lógica probada vacía el planificador y muestra un aviso. Cuando Android restringe las alarmas exactas, la aplicación conserva la alternativa de alarma aproximada, cuya entrega puede retrasarse. El comportamiento de permisos del sistema queda pendiente.

## Incidencias y seguimiento

| Incidencia | Corrección y seguimiento |
| --- | --- |
| La cancelación correcta dependía de que un segundo GET respondiera antes de actualizar la cita y su recordatorio. | La actualización local se ejecuta al confirmarse la cancelación o al detectar que la cita ya no está disponible. La lista REST sustituye el listado local y se filtran bajas conocidas durante la sesión, incluso tras reiniciar. Se conserva el historial de canceladas informado por la API. Regresión C01 e integración I01. |
| Una cita eliminada podía reaparecer desde una lista atrasada. | Se oculta el estado 'Eliminada' y se persisten las bajas detectadas en SecureStorage de la sesión. Si el servidor sigue enviando una cita como activa a un cliente que aún desconoce su eliminación, se requiere corrección en el listado de la API. |
| Sin conexión al reabrir se perdía la consulta del comprobante. | Se persiste el último folio utilizable, se comprueba su propietario y se presenta en Folios. La caché se usa mientras no exista una lista nueva del servidor. Regresión S03. |
| Las sesiones persistidas antiguas carecían de expiración comprobable y el código no aplicaba la expiración durante el uso. | Se requiere volver a iniciar sesión con una versión vigente y se vigila su vencimiento durante la sesión. Se limpia el estado ante HTTP 401 o un perfil incompatible. Regresiones S01–S05. |
| Una revocación del permiso podía conservar alarmas antiguas. | Se cancela la programación al detectar la denegación y se recalcula con las citas vigentes cuando corresponde. Regresiones N01 y C01. |
| HTTP 204 y errores con JSON de tipo arreglo provocaban respuestas inesperadas. Debug permitía tráfico claro desde el manifiesto. | Se reconoce 204 para operaciones de confirmación, se maneja el JSON de error no objeto y se restringe el tráfico a HTTPS. Regresiones E01, I01 y comprobación de manifiesto. |
| La restauración inicial de NuGet falló con NU1301. También se detectaron rutas de artefactos inadecuadas y un XACIC7019 durante el recorte Release al escribir en la caché global de paquetes. | Se restauraron los paquetes con acceso autorizado y se usaron rutas absolutas, una caché de paquetes del proyecto y la caché NuGet global como fuente local. Se conservaron los registros de los intentos fallidos. |

## Procedimiento reproducible

Ejecutar desde la raíz en PowerShell. La instalación de paquetes puede requerir acceso a NuGet. El ejemplo usa la caché NuGet global como fuente para Android. Si la caché está vacía, restaurar primero las dependencias de Android desde la fuente habitual del proyecto. El proyecto de pruebas crea solo el servicio HTTP local. Los comandos generan registros independientes por configuración.

~~~powershell
New-Item -ItemType Directory -Force evidencias | Out-Null
$testsOutput = Join-Path (Get-Location) 'artifacts/tests'
$androidOutput = Join-Path (Get-Location) 'artifacts/android'
$androidPackages = Join-Path (Get-Location) 'artifacts/android-packages'
$nugetCache = Join-Path $env:USERPROFILE '.nuget/packages'
foreach ($config in 'Debug', 'Release') {
    $name = $config.ToLowerInvariant()
    dotnet test tests/FilaCero.Tests -c $config -p:UseArtifactsOutput=true "-p:ArtifactsPath=$testsOutput" -p:NuGetAudit=false --logger "trx;LogFileName=$name.trx" --results-directory evidencias *> "evidencias/pruebas-$name.log"
    dotnet build src/FilaCero.Mobile -f net11.0-android -c $config -p:UseArtifactsOutput=true "-p:ArtifactsPath=$androidOutput" "-p:RestorePackagesPath=$androidPackages" "-p:RestoreSources=$nugetCache" -p:NuGetAudit=false *> "evidencias/apk-$name.log"
    if ($LASTEXITCODE -eq 0) {
        Copy-Item "$androidOutput/bin/FilaCero.Mobile/${name}_net11.0-android/mx.uts.filacero-Signed.apk" "evidencias/FilaCero-$config.apk"
    }
}
~~~

## Casos pendientes en un dispositivo y entorno autorizados

Ejecutar cada caso con ambos APK. Registrar versión de Android, fecha, resultado, código HTTP cuando corresponda y capturas sin información personal.

| ID | Procedimiento | Criterio de aceptación |
| --- | --- | --- |
| P01 | Instalar y abrir cada APK en un emulador o teléfono de pruebas. Registrar paciente ficticio, probar campos inválidos, iniciar sesión, reiniciar, cerrar sesión y volver a abrir. | Las validaciones se muestran, la sesión vigente se restaura y al cerrar se vuelve al acceso sin datos de la cuenta. |
| P02 | Agendar, consultar y cancelar citas contra la API de pruebas que persiste en PostgreSQL. Eliminar una cita de prueba desde el flujo autorizado y actualizar el móvil. | La API y el móvil coinciden, la cita eliminada desaparece y el horario se libera cuando aplica. |
| P03 | Mostrar y escanear el QR. Descargar el PNG, abrirlo desde Galería o desde Compartir en Android antiguo y consultar el último folio en modo avión después de reabrir. | El QR coincide con el folio visible, la imagen abre y el modo offline solo muestra el comprobante del paciente vigente. |
| P04 | Denegar y conceder notificaciones y alarmas exactas. Probar una cita con aviso próximo, reiniciar el equipo y cancelar otra antes del disparo. | La denegación preserva los demás flujos. La alarma exacta se entrega una hora antes con permiso, y la cancelada no aparece. Verificar también la alternativa aproximada. |
| P05 | Con la API autorizada, revisar JWT vencido, firma inválida, audiencia incorrecta, rol no paciente y acceso a citas ajenas con dos cuentas ficticias. Verificar HTTPS y expiración con el APK activo y en segundo plano. | El servicio rechaza las credenciales inválidas o el acceso ajeno, y el móvil limita el acceso a pacientes y limpia la sesión vencida. |
| P06 | Verificar SecureStorage y la ausencia de restauración de datos de otra cuenta con una instalación de pruebas y reinicio. | Las claves se gestionan mediante el almacenamiento protegido de Android, y al alternar cuentas no se recupera el comprobante anterior. |
| P07 | Interrumpir la conexión al consultar y al guardar contra el entorno de pruebas, restaurarla y reintentar. | La interfaz informa el fallo, reacciona al volver la red y la consulta confirma el estado antes de repetir una operación de escritura. |

## Resultados finales y métricas

| Configuración | Aprobadas xUnit | Fallidas xUnit | Omitidas xUnit | Aprobación en pruebas ejecutadas | Casos manuales pendientes |
| --- | ---: | ---: | ---: | ---: | ---: |
| Debug | 23 | 0 | 0 | 100 % | 7 |
| Release | 23 | 0 | 0 | 100 % | 7 |

El porcentaje usa las ejecuciones automatizadas como denominador. Los casos manuales P01–P07 están fuera de esa métrica. La integración REST local I01 se ejecutó en las dos configuraciones.

- **Debug** · [Resultados TRX](evidencias/debug.trx) · [Consola de pruebas](evidencias/pruebas-debug.log) · [Compilación](evidencias/apk-debug.log)
- **Release** · [Resultados TRX](evidencias/release.trx) · [Consola de pruebas](evidencias/pruebas-release.log) · [Compilación](evidencias/apk-release.log)
- **Seguimiento** · [Restauración final de xUnit](evidencias/restore-pruebas.log) · [Primer intento de pruebas](evidencias/pruebas-debug-intento-inicial.log) · [Primer empaquetado Release](evidencias/apk-release-intento-inicial.log) · [Intento de restauración de caché aislada](evidencias/apk-restore-cache-intento.log)

## APK y comprobaciones del paquete

| Configuración | Resultado | Evidencias |
| --- | --- | --- |
| Debug | Compilación aprobada, 0 errores y 50 advertencias. Firma, permisos, HTTPS obligatorio en el manifiesto y copias de seguridad deshabilitadas verificados. | [APK Debug](evidencias/FilaCero-Debug.apk) · [Firma](evidencias/firma-debug.log) · [Manifiesto](evidencias/manifiesto-debug.log) |
| Release | Compilación aprobada, 0 errores y 50 advertencias. Se verificaron la firma, los mismos atributos y permisos, y que el APK no habilita la depuración. | [APK Release](evidencias/FilaCero-Release.apk) · [Firma](evidencias/firma-release.log) · [Manifiesto](evidencias/manifiesto-release.log) |

Las advertencias de compilación incluyen nulabilidad de eventos, API de MAUI obsoletas y análisis de compatibilidad de Android. Se usó el certificado Android Debug para ambos APK de pruebas. Para distribución se requiere la configuración de firma correspondiente. [SHA-256 y tamaños](evidencias/apk-sha256.txt)

## Conclusión

Las dos configuraciones pasaron las 23 pruebas automatizadas, completaron la integración con el servidor REST de pruebas y generaron APK con firmas verificadas. La actualización de citas y recordatorios, el aislamiento del folio offline, la expiración y el control de acceso del cliente quedaron cubiertos por regresiones. Los casos P01–P07 siguen pendientes de un dispositivo Android y una API con PostgreSQL de pruebas autorizada. Hasta completarlos, la verificación del servicio real, del almacenamiento nativo, de los permisos y de la entrega de avisos sigue abierta.
