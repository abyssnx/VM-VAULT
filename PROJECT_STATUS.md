# Estado del proyecto

Actualizado: 2026-12-09 · versión 0.1.0

## Verificado
- `dotnet test`: 33 pruebas superadas (cifrado, vector RFC 9106, contraseña incorrecta, manipulación e intercambio de registros, rebaja de parámetros KDF, cambio de contraseña maestra, copia y verificación, bóveda bloqueada, rutas con espacios, inyección de argumentos, parsers de VBoxManage/VMX/vmrun, sincronización con máquinas movidas, clones y desaparecidas, CSV).
- Integración real de solo lectura con VirtualBox 7.2.4 (detección y listado).
- Detección real de VMware Workstation 17.6.4 (sin máquinas registradas en el equipo de pruebas).
- Interfaz probada en modo portable: creación y desbloqueo de bóveda, dashboard, listado, ficha, alta de credencial, copia de contraseña y limpieza del portapapeles (incluido respetar una copia posterior del usuario).
- Instalador: instalación silenciosa por usuario, arranque del ejecutable instalado, desinstalación conservando `%LOCALAPPDATA%\VMVault`.

## Pendiente de verificar en uso real
- Acciones iniciar/apagar/suspender contra máquinas reales (no se han ejecutado para no alterar las VMs del usuario).
- VMware con máquinas reales (IP vía VMware Tools, snapshots).
- Escalado DPI en monitores mixtos.

## Limitaciones conocidas
- Ejecutables sin firma digital.
- Notas Markdown sin vista previa renderizada.
- Mostrar o copiar una contraseña crea una cadena en memoria gestionada que no puede ponerse a cero (ver SECURITY.md).
- VMs de VMware cifradas: no se controlan (requerirían pasar la contraseña por línea de comandos).
- El tema Fluent de WPF usa el color de énfasis de Windows en los botones principales.
