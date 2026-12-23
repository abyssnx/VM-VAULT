# VM Vault

[![CI](https://github.com/abyssnx/VM-VAULT/actions/workflows/ci.yml/badge.svg)](https://github.com/abyssnx/VM-VAULT/actions/workflows/ci.yml)
[![Licencia: MIT](https://img.shields.io/badge/licencia-MIT-blue.svg)](LICENSE)

**Español** · [English](README.en.md)

<!-- Capturas: añadir en docs/img/ (con datos de demostración) y enlazarlas aquí. -->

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
- **Interfaz personalizable**: asistente en el primer inicio con estilos de partida; tema, color de acento, densidad, tamaño, página inicial, vista de máquinas y barra lateral (mostrar, ocultar y reordenar cada apartado).
- Tema oscuro y claro, icono en el área de notificación, arranque con Windows opcional, instancia única.
- Instalador por usuario (sin administrador) y versión portable.

## Descargas

**[⬇ Descargar la última versión](https://github.com/abyssnx/VM-VAULT/releases/latest)**: en la página de la release, abre «Assets» y elige el archivo de tu sistema.

| Sistema | Archivo | Estado |
|---|---|---|
| Windows 10/11 (x64) | `VMVault-Setup-<versión>.exe` (instalador) | Plataforma principal |
| Windows 10/11 (x64) | `VMVault-<versión>-portable-win-x64.zip` (sin instalar) | Estable |
| Linux (x86_64) | `VMVault-<versión>-x86_64.AppImage` | En desarrollo: la interfaz funciona; faltan integraciones (ver [ROADMAP](ROADMAP.md)) |
| Linux (x86_64) | `VMVault-<versión>-linux-x64.tar.gz` | En desarrollo |
| macOS 12+ (Apple Silicon) | `VMVault-<versión>-macos-arm64.zip` | Experimental: compilado por el CI, sin probar en un Mac real |
| macOS 12+ (Intel) | `VMVault-<versión>-macos-x64.zip` | Experimental |

Todos los paquetes son autocontenidos: **no hace falta instalar .NET**. Junto a ellos está `SHA256SUMS.txt` para comprobar que la descarga no se ha alterado.

### Aplicación sin firma digital

Los ejecutables **no están firmados**: no se ha pagado un certificado de firma de código. Esto implica que:

- Windows (SmartScreen) y macOS (Gatekeeper) pueden mostrar un aviso de editor desconocido. Abajo se explica cómo continuar.
- El sistema no puede confirmar que el archivo lo ha publicado Abyss ni que nadie lo ha modificado.
- Algunos antivirus, el Control inteligente de aplicaciones de Windows 11 o las políticas de un equipo de empresa pueden bloquearlos.

Descárgalos solo desde las [releases de este repositorio](https://github.com/abyssnx/VM-VAULT/releases) y compara el archivo con `SHA256SUMS.txt`. Esa comprobación detecta descargas dañadas o alteradas por el camino, pero no sustituye a una firma. La falta de firma no influye en el cifrado de la bóveda.

## Instalación

### Windows

**Con instalador (recomendado)**
1. Descarga `VMVault-Setup-<versión>.exe`.
2. Ábrelo. Si aparece «Windows protegió tu PC», pulsa **Más información → Ejecutar de todas formas**.
3. Sigue el asistente (no pide permisos de administrador). Puedes elegir acceso directo en el escritorio y arranque con Windows.
4. Abre VM Vault desde el menú Inicio y crea tu contraseña maestra. **Si la olvidas, no hay forma de recuperar la bóveda.**
5. Para anclarlo a la barra de tareas: clic derecho sobre el icono en ejecución → *Anclar a la barra de tareas*.

**Portable (sin instalar)**
1. Descarga `VMVault-<versión>-portable-win-x64.zip`.
2. Clic derecho → *Propiedades* → marca **Desbloquear** → Aceptar (evita el aviso de SmartScreen en cada archivo).
3. Descomprímelo donde quieras (también en un USB) y ejecuta `VMVault.exe`.
4. La bóveda y la configuración se guardan en la subcarpeta `Data`. Para usar la ubicación estándar, borra `portable.flag`.

**Comprobar la descarga** (opcional, en PowerShell):
```powershell
Get-FileHash .\VMVault-Setup-<versión>.exe -Algorithm SHA256   # compara con SHA256SUMS.txt
```

### Linux

**AppImage (recomendado)**
```bash
chmod +x VMVault-<versión>-x86_64.AppImage
./VMVault-<versión>-x86_64.AppImage
```
Si da un error de FUSE, instala `libfuse2` (Debian/Ubuntu: `sudo apt install libfuse2t64`, o `libfuse2` en versiones antiguas) o ejecútalo con `--appimage-extract-and-run`.

**tar.gz**
```bash
tar -xzf VMVault-<versión>-linux-x64.tar.gz
cd VMVault-<versión>-linux-x64
./VMVault
```
Para usarlo en modo portable (datos junto al programa): `touch portable.flag` en esa carpeta.

Los datos se guardan en `~/.local/share/VMVault` con permisos `0700`. Comprobar la descarga: `sha256sum -c SHA256SUMS.txt --ignore-missing`.

### macOS (experimental)

1. Descarga el zip de tu Mac: `macos-arm64` para Apple Silicon (M1 o posterior) o `macos-x64` para Intel. Lo ves en el menú Apple → *Acerca de este Mac*.
2. Descomprímelo y arrastra **VM Vault.app** a *Aplicaciones*.
3. La app no está notarizada por Apple. La primera vez, haz clic derecho sobre ella → **Abrir** → **Abrir**. Si macOS dice que «está dañada», ejecuta en Terminal:
   ```bash
   xattr -dr com.apple.quarantine "/Applications/VM Vault.app"
   ```
4. Los datos se guardan en `~/Library/Application Support/VMVault`.

En Linux y macOS ya funcionan la bóveda, las credenciales, las notas, el portapapeles, las copias de seguridad, el bloqueo por inactividad y los servidores (Proxmox incluido). Todavía **no** funcionan la detección de VirtualBox y VMware, el bloqueo al bloquear la sesión, el arranque automático ni las conexiones SSH/RDP desde la app (copia el usuario y conéctate desde tu terminal). Ver [ROADMAP](ROADMAP.md).

### Compilar desde el código

```bash
git clone https://github.com/abyssnx/VM-VAULT.git && cd VM-VAULT
dotnet test                                    # requiere .NET 10 SDK
dotnet run --project src/VMVault.App           # abre la app
tools/ui-run.sh --clean                        # Linux/macOS: modo portable con datos de prueba
```
En Windows, `.\build.ps1` genera el instalador (requiere Inno Setup 6), el ZIP portable y `SHA256SUMS.txt` en `artifacts/`.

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

## Contribuir y seguridad

- [CONTRIBUTING.md](CONTRIBUTING.md): cómo preparar el entorno y enviar cambios.
- Vulnerabilidades: **no** abras un issue público; usa el [aviso privado](https://github.com/abyssnx/VM-VAULT/security/advisories/new) (ver [SECURITY.md](SECURITY.md#informar-de-vulnerabilidades)).
- VM Vault **no ha sido auditado** por terceros. Úsalo sabiendo sus [limitaciones](SECURITY.md#modelo-de-amenazas).

## Documentación

- [ARCHITECTURE.md](ARCHITECTURE.md): estructura y decisiones técnicas.
- [SECURITY.md](SECURITY.md): modelo de amenazas, criptografía y limitaciones.
- [ROADMAP.md](ROADMAP.md), [CHANGELOG.md](CHANGELOG.md), [PROJECT_STATUS.md](PROJECT_STATUS.md).

## Licencia

[MIT](LICENSE) © 2026 Abyss ([abyssnx](https://github.com/abyssnx)). Puedes usar, modificar y distribuir VM Vault gratis; se ofrece sin garantía. Que los ejecutables no estén firmados no afecta a esta licencia.
