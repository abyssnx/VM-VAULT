# Changelog

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/). Versionado semántico.

## [0.1.0] - 2026-12-09

Primera versión funcional.

### Añadido
- Bóveda SQLite cifrada (Argon2id + AES-256-GCM) con contraseña maestra, cambio de contraseña y verificación de integridad.
- Integración con VirtualBox (VBoxManage) y VMware Workstation (vmrun + VMX): inventario, estado, hardware, red, IP y snapshots; iniciar, apagar, suspender y abrir.
- Máquinas manuales y datos manuales que no se sobrescriben al actualizar el inventario.
- Gestor de credenciales con historial cifrado, generador, robustez y reutilización.
- Portapapeles protegido, visualización temporal, bloqueo automático y al bloquear Windows.
- Categorías, etiquetas, favoritos, búsqueda global y filtros.
- Conexiones rápidas SSH, RDP y web.
- Copias cifradas manuales/automáticas, verificación, restauración e importación CSV.
- Interfaz WPF en tema oscuro y claro, bandeja del sistema, arranque con Windows, instancia única.
- Logotipo e icono propios, instalador Inno Setup por usuario y versión portable.
- 33 pruebas automatizadas.
