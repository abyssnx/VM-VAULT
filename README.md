# VM Vault

Aplicación de escritorio para Windows 10/11 (y, en desarrollo, Linux) que centraliza el inventario, la documentación y las credenciales de las máquinas virtuales de laboratorio (VMware Workstation, Oracle VirtualBox y Microsoft Hyper-V). Funciona 100 % en local: sin nube, sin telemetría y sin cuentas.

## Funcionalidades

- **Bóveda cifrada**: contraseña maestra, Argon2id + AES-256-GCM, todo el contenido cifrado (no solo las contraseñas). Ver [SECURITY.md](SECURITY.md).
- **Inventario automático**: VirtualBox (VBoxManage), VMware Workstation (vmrun + archivos `.vmx`) Hyper-V (PowerShell; requiere el grupo «Administradores de Hyper-V»), WSL (`wsl.exe`) y contenedores Docker (CLI `docker`). Cada hipervisor es un módulo que se puede desactivar. Datos: con CPU, RAM, discos, adaptadores, MAC, IP (si hay Guest Additions / VMware Tools) y snapshots.
- **Control de máquinas**: iniciar (con interfaz o en segundo plano), apagado ordenado ACPI, suspender y abrir en el hipervisor.
- **Máquinas manuales** para equipos físicos o hipervisores no soportados.
- **Credenciales por máquina**: usuario, contraseña, dominio, tipo de cuenta, servicio, puerto, URL, notas privadas cifradas, caducidad, favoritos e historial cifrado de contraseñas.
- Copiar usuario/contraseña con **limpieza automática del portapapeles** (sin borrar lo que copies después) y exclusión del historial del portapapeles de Windows.
- Mostrar contraseña temporalmente, **generador** con CSPRNG y detección local de contraseñas **débiles y reutilizadas**.
- Categorías y subcategorías, etiquetas, favoritos, filtros por estado y **búsqueda global** (nombre, IP, hostname, usuario, SO, etiqueta, MAC…).
- Notas técnicas en Markdown por máquina.
- **Informe de salud de la bóveda**, **snapshots** (crear y restaurar en VirtualBox y VMware) y **plantillas de laboratorio** (AD, pentesting, firewall, malware).
- **Conexiones rápidas** SSH (OpenSSH / Windows Terminal), RDP (mstsc) y web. Las contraseñas nunca se pasan por línea de comandos.
- **Copias de seguridad cifradas** manuales y automáticas con rotación, verificación de integridad y restauración segura (siempre guarda antes la bóveda actual). Importación CSV con advertencias.
- Bloqueo manual (Ctrl+L), por inactividad, al bloquear Windows y opcionalmente al minimizar.
- **Interfaz personalizable**: asistente en el primer inicio con estilos de partida; tema, color de acento, densidad, tamaño, página inicial, vista de máquinas y secciones de la barra lateral.
- Tema oscuro y claro, icono en el área de notificación, arranque con Windows opcional, instancia única.
- Instalador por usuario (sin administrador) y versión portable.

## Linux (en desarrollo)

Desde 0.7.0 la interfaz usa Avalonia y arranca en Linux. Todavía no hay paquetes ni algunas integraciones (ver [ROADMAP.md](ROADMAP.md)). Para probarla con datos de prueba:

```bash
tools/ui-run.sh --clean     # compila en .run/ en modo portable y la abre
```

Los datos van a `~/.local/share/VMVault` (o a `Data/` en modo portable), con permisos `0700`.

## Instalación

1. Ejecuta `VMVault-Setup-<versión>.exe` (no requiere permisos de administrador).
2. Elige si quieres acceso directo en el escritorio y arranque con Windows.
3. Para anclarlo a la barra de tareas: clic derecho sobre el icono en ejecución → *Anclar a la barra de tareas*.

**Versión portable**: descomprime `VMVault-<versión>-portable-win-x64.zip`. Los datos se guardan en la subcarpeta `Data`.

Los ejecutables **no están firmados digitalmente**; Windows SmartScreen puede mostrar un aviso la primera vez.

## Uso rápido

| Acción | Cómo |
|---|---|
| Leer el inventario de los hipervisores | F5 o botón «Actualizar inventario» |
| Abrir la ficha de una máquina | Clic en su nombre, doble clic en la fila o menú contextual |
| Buscar en todo | Ctrl+F |
| Búsqueda rápida: copiar contraseña (Intro), usuario (Ctrl+U) o abrir la ficha (Ctrl+O) | Ctrl+K |
| Bloquear la bóveda | Ctrl+L, icono del candado o menú de la bandeja |
| Volver atrás | Alt+← |

Las máquinas VMware se descubren desde el inventario de Workstation, las máquinas en ejecución y las carpetas que añadas en *Configuración → Hipervisores*.

## Datos

| Elemento | Ubicación |
|---|---|
| Bóveda | `%LOCALAPPDATA%\VMVault\vault.vmvault` |
| Preferencias (no secretas) | `%LOCALAPPDATA%\VMVault\settings.json` |
| Copias automáticas | `%LOCALAPPDATA%\VMVault\Backups\` (configurable) |

Actualizar o desinstalar **nunca** borra la bóveda.

## Compilación

Requisitos: .NET 10 SDK e Inno Setup 6 (solo para el instalador de Windows).

```powershell
.\build.ps1
```

Genera en `artifacts/` el instalador, el ZIP portable y `SHA256SUMS.txt`. Pruebas: `dotnet test`.

## Documentación

- [ARCHITECTURE.md](ARCHITECTURE.md): estructura y decisiones técnicas.
- [SECURITY.md](SECURITY.md): modelo de amenazas, criptografía y limitaciones.
- [ROADMAP.md](ROADMAP.md), [CHANGELOG.md](CHANGELOG.md), [PROJECT_STATUS.md](PROJECT_STATUS.md).
