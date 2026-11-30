# FilaCero Móvil (solo usuarios) — internet + recordatorios

Se conserva el proyecto `FilaCero_PWA/FilaCero.sln` con .NET MAUI 11.

## Cambios

- **Nunca se usa localhost ni la computadora** para conectar: ambos tipos de compilación apuntan a `ApiConfiguration.ProductionApiUrl`.
- **Solo rol `usuario`**: se rechazará un inicio de sesión de rol `admin`, y cualquier sesión antigua de admin se cerrará. Las pantallas `AdminPage.xaml` / `.cs` y las llamadas `api/admin` se quitaron del móvil. El servidor original sigue permitiendo a los administradores utilizar la PWA.
- **Recordatorio local una hora antes** de cada cita `Agendada` de `api/citas/mias`. Las fechas/horas se convierten desde `America/Hermosillo` (zona configurada en tu API) al reloj del teléfono.
- **Notificaciones Android/iOS**: permiso explícito; en Android hay alarma del sistema, reprogramación al reiniciar y cancelación al anular una cita o cerrar sesión. En Android 12+ la hora exacta puede retrasarse si no está autorizado `SCHEDULE_EXACT_ALARM`; en Android 13+ se necesita permiso de notificaciones. iOS usa el centro de notificaciones local.

## Activar conexión sin computadora

1. Publica tu API .NET en un servicio HTTPS permanente (se incluye un ZIP aparte con Dockerfile y guía Railway). PostgreSQL debe estar alojada y accesible para la API.
2. Comprueba el dominio en **cualquier teléfono** sin Wi-Fi de la computadora, por ejemplo `https://TU-DOMINIO-REAL/api/salud`.
3. Cambia SOLO esta línea en `src/FilaCero.Mobile/Services/ApiConfiguration.cs`:

```csharp
public const string ProductionApiUrl = "https://TU-DOMINIO-REAL";
```

   No pongas una URL que termine en `/swagger`, `/api`, la IP de la PC, ni el dominio de la PWA si esta no sirve los endpoints directamente.
4. En Visual Studio 2026 abre `FilaCero.sln`, selecciona `FilaCero.Mobile` + Android y compila. Reinstala la APK modificada en tu teléfono.
5. En **Inicio → Ajustes → Comprobar conexión** prueba la API. Inicia sesión con una cuenta **usuario**.
6. En **Ajustes → Activar recordatorios** concede el permiso de notificaciones. Se vuelve a pedir el permiso al reservar cita. Crea una cita para más de una hora en el futuro y confirma el estado de recordatorios.

## Limitaciones de los avisos locales

- Si reservas una cita desde la PWA, debes abrir la app móvil al menos una vez después para que descargue y programe el aviso. Si nunca abre, no existe recordatorio local.
- Si cancelas desde la PWA mientras el teléfono no vuelve a sincronizar, una notificación ya programada podría seguir apareciendo. Al actualizar la app se cancela.
- Si agendaste con menos de una hora de anticipación, no se dispara un aviso atrasado.
- Desinstalación, restricciones de batería, permisos denegados y modo ahorro pueden impedir o retrasar notificaciones. Android puede requerir autorización del usuario para alarmas exactas.
- Para garantizarlas desde el servidor, y para citas creadas/canceladas en cualquier dispositivo sin abrir la app, sería necesario FCM/APNs, tokens registrados, worker persistente y control de envíos/cancelaciones.

## Estado de la entrega

El código está preparado; **no hay un dominio real configurado** porque no se proporcionó uno ni credenciales del alojamiento. Sin publicar el backend y pegar el dominio, la app mostrará que falta configurar la API. No está probado en dispositivos físicos ni compilado: este entorno no dispone de .NET MAUI/Android SDK. Requiere comprobación en Visual Studio antes de distribuir.
