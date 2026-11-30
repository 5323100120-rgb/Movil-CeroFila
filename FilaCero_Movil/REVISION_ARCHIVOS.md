# Archivos actualizados

Los nombres principales de la aplicación móvil no cambiaron:

- `src/FilaCero.Mobile/App.xaml` + `App.xaml.cs`: tema visual teal/navy y ventana principal.
- `src/FilaCero.Mobile/MainTabsPage.cs`: Inicio, Cuenta, Citas, Triaje, Folio.
- `src/FilaCero.Mobile/Pages/HomePage.xaml(.cs)`: nueva pantalla de inicio.
- `src/FilaCero.Mobile/Pages/RegisterPage.xaml(.cs)`: ahora inicio de sesión y registro contra la API real.
- `src/FilaCero.Mobile/Pages/TicketPage.xaml(.cs)`: ahora citas, horarios, cancelación, acciones de triaje y folio.
- `src/FilaCero.Mobile/Pages/TriagePage.xaml(.cs)`: triaje asociado a una cita real.
- `src/FilaCero.Mobile/Pages/SettingsPage.xaml(.cs)`: salud de API, cierre de sesión, acceso al panel admin.
- `src/FilaCero.Mobile/Pages/FolioPage.xaml(.cs)`: nuevo QR de folio de cita.
- `src/FilaCero.Mobile/Pages/AdminPage.xaml(.cs)`: nueva vista de citas de solo lectura.
- `src/FilaCero.Mobile/Services/FilaCeroApi.cs`: cliente REST para endpoints de FilaCero.Api.
- `src/FilaCero.Mobile/Services/AppState.cs`: JWT/usuario y consultas de sucursales/citas.
- `src/FilaCero.Mobile/Services/ApiModels.cs`: nuevos DTO para el JSON de la API.
- `src/FilaCero.Mobile/Services/ApiConfiguration.cs`: base URL de API en puerto 5138.
- `src/FilaCero.Mobile/Platforms/Android/AndroidManifest.Release.xml`: restringir HTTP en Release.

Se eliminó `QueueStream.cs` del cliente móvil porque la API .NET principal no expone `/ws/queues`. La solución `FilaCero.sln` referencia únicamente `FilaCero.Mobile` y el proyecto compartido `FilaCero.Domain`, sin la API ni pruebas de demostración que traía el ZIP móvil anterior. La API que se ejecuta es la del otro ZIP proporcionado.
