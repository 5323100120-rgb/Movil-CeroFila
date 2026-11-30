# Actualización de interfaz y comprobantes
- Barra inferior: Inicio, Citas, Agendar, Triaje. Folio se abre desde el botón Ver folio QR de cada cita; Volver a mis citas cierra la pantalla de detalle.
- PNG de 1440 x 1680: tipografía antialias, encabezado FilaCero, folio, QR de módulos cuadrados y margen blanco. Se genera fuera del hilo de UI con SkiaSharp. Android 10+ conserva el guardado en Pictures/FilaCero; otros dispositivos usan compartir.
- Descarga: indicador animado, texto de progreso, bloqueo de pulsaciones repetidas y mensaje final.
- Acceso: diseño renovado, alternancia entre login y registro, mostrar/ocultar contraseña, indicador de carga y errores en el formulario.
- Registro: nombre 3–100 caracteres, letras Unicode y separadores permitidos; correo con formato válido; teléfono opcional de 10 dígitos; contraseña de al menos 8 caracteres, letra y número, máximo 72 bytes UTF-8; confirmación exacta. No cambia el contrato de la API. La API sigue siendo responsable de la validación del servidor y unicidad del correo.
- Dependencias nuevas: SkiaSharp 3.119.1 y sus recursos nativos por plataforma. Restaurar NuGet al abrir la solución.
- Verificación local: XML de XAML y csproj, manejadores de eventos, referencias de navegación, ZIP. No se dispone del SDK MAUI/.NET para compilar ni ejecutar en un dispositivo.
