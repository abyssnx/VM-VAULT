## VM Vault 0.7.0

Gestor local de inventario y credenciales para laboratorios virtualizados: VMware Workstation, VirtualBox, Hyper-V, WSL, Docker y ahora **Proxmox VE**. Sin nube, sin telemetría y sin cuentas.

### Novedades

**🖥️ Multiplataforma (fase 1)**
- Interfaz nueva en **Avalonia UI**: mismas pantallas, atajos y temas en Windows, y la app ya arranca en **Linux** (bóveda, credenciales, portapapeles con borrado automático, búsqueda rápida, bloqueo y copias).
- Paquetes experimentales para **macOS** (Apple Silicon e Intel).

**🌐 Apartado «Servidores»**
- Guarda los hosts que administras desde el navegador: Proxmox VE y Backup Server, ESXi, vCenter, XCP-ng, pfSense/OPNsense, NAS…
- Con solo la IP construye la URL habitual de cada producto y la abre con un clic. Las credenciales se rellenan como acceso web.

**📦 Inventario de Proxmox VE por API (solo lectura)**
- Con un token de API de rol PVEAuditor, guardado cifrado, lee las VMs (QEMU) y los contenedores (LXC) con su estado, nodo, CPU, RAM y disco.
- Botón **Consola** para abrir el noVNC de cada máquina.
- Certificados autofirmados: confirmas la huella SHA-256 una vez y VM Vault confía solo en ese certificado para ese servidor.
- Las máquinas que desaparecen se marcan como «No encontrada» y nunca se borran.

**🔒 Seguridad**
- Revisión interna previa a la publicación ([informe](https://github.com/abyssnx/VM-VAULT/blob/main/docs/revision-seguridad-2026-12.md)). Se ha corregido una inyección de comandos a través de Windows Terminal: un `;` en el usuario SSH podía abrir otro programa. También se ignoran las rutas relativas del `PATH` al buscar ejecutables.
- El cliente de Proxmox solo hace peticiones GET, con TLS siempre verificado y sin el token en los mensajes de error.
- Las contraseñas de los diálogos se ponen a cero en memoria después de usarlas.

**📄 Proyecto**
- Licencia **MIT**, README en español e inglés con instrucciones de instalación, guía de contribución y un canal privado para informar de vulnerabilidades.

### ⚠️ Antes de actualizar
- La bóveda pasa al **esquema v2** la primera vez que la desbloqueas con 0.7.0, y **las versiones anteriores ya no podrán abrirla**. Haz antes una copia de seguridad desde *Copias de seguridad*.
- Actualizar o desinstalar nunca borra la bóveda (`%LOCALAPPDATA%\VMVault`).

### Descargas

| Sistema | Archivo | Estado |
|---|---|---|
| Windows 10/11 (x64) | `VMVault-Setup-0.7.0.exe` (instalador) | Plataforma principal |
| Windows 10/11 (x64) | `VMVault-0.7.0-portable-win-x64.zip` | Plataforma principal |
| Linux (x86_64) | `VMVault-0.7.0-x86_64.AppImage` / `VMVault-0.7.0-linux-x64.tar.gz` | En desarrollo |
| macOS 12+ | `VMVault-0.7.0-macos-arm64.zip` / `-macos-x64.zip` | Experimental, sin probar en un Mac real. Se adjuntan cuando el CI de macOS termina |

Instrucciones paso a paso: [README](https://github.com/abyssnx/VM-VAULT#descargas) · [English](https://github.com/abyssnx/VM-VAULT/blob/main/README.en.md#downloads). Comprueba las descargas con `SHA256SUMS.txt`.

Los ejecutables **no están firmados** con un certificado de desarrollador, así que Windows SmartScreen y macOS Gatekeeper mostrarán un aviso la primera vez. VM Vault **no ha sido auditado** por terceros.

Lista completa de cambios: [CHANGELOG.md](https://github.com/abyssnx/VM-VAULT/blob/main/CHANGELOG.md).
