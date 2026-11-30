# Nuevo flujo de acceso
- Arranque en frío: pantalla de acceso (login por defecto), sin barra inferior.
- Crear cuenta cambia el formulario; utiliza los endpoints originales y después inicia sesión.
- Autenticación exitosa: reemplaza la raíz de la ventana por Inicio, sin volver al login con Atrás.
- Navegación inferior: Inicio, Citas, Triaje, Folio. Navegación por ruta, no por índice.
- Cerrar sesión desde Configuración vuelve al acceso; respuestas HTTP 401 autenticadas también invalidan la sesión.
- Se conserva el dominio de la API y los contratos de citas, triaje, folio y recordatorios.

## Pruebas manuales pendientes en Android/iOS
1. Abrir desde proceso cerrado: verificar login y ausencia de pestañas.
2. Probar credenciales inválidas, registro y acceso de usuario existente.
3. Comprobar Inicio, Citas, Triaje, Folio y accesos directos.
4. Verificar reserva, cancelación, QR y recordatorios.
5. Cerrar sesión desde Configuración, pulsar Atrás y acceder con otra cuenta.
6. Probar token vencido y reinicio en frío.

Revisión estática de XML y eventos realizada; no se compiló en el entorno de edición porque no dispone del SDK .NET/MAUI.
