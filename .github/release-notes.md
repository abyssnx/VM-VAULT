## VM Vault 0.8.0

Barra lateral a tu medida y ventanas que siempre caben en la pantalla, también en portátiles con escalado.

### Novedades

**🧭 Barra lateral personalizable**
- Muestra u oculta cualquier apartado, incluidos Inicio, Todas las máquinas y los de cada hipervisor (VMware, VirtualBox, Hyper-V, WSL, Docker y Servidores/Proxmox). Configuración siempre queda visible.
- Cambia el orden con las flechas. Los separadores se colocan solos y «Restablecer» vuelve al orden original con todo visible.
- Está en *Configuración → Personalización* y en el asistente de primer inicio.
- Ocultar un apartado no borra datos ni desactiva el hipervisor: sus máquinas siguen en «Todas las máquinas».

### Correcciones

**🖥️ Ventana más grande que la pantalla**
- En portátiles con escalado de Windows del 125–150 %, la barra de título quedaba fuera de la pantalla y no se podía minimizar, maximizar ni cerrar. Ahora cada ventana se ajusta a la pantalla donde se abre, y la principal se abre maximizada si no cabe.
- El asistente de personalización y la creación de laboratorios muestran una barra de desplazamiento en lugar de salirse por abajo.

### Antes de actualizar
- **Desde 0.7.0**: el formato de la bóveda no cambia. Instala encima y sigue trabajando.
- **Desde 0.6.0 o anterior**: la bóveda pasa al **esquema v2** la primera vez que la desbloqueas, y **las versiones anteriores a 0.7.0 ya no podrán abrirla**. Haz antes una copia de seguridad desde *Copias de seguridad*.
- Actualizar o desinstalar nunca borra la bóveda (`%LOCALAPPDATA%\VMVault`).

### Descargas

| Sistema | Archivo | Estado |
|---|---|---|
| Windows 10/11 (x64) | `VMVault-Setup-0.8.0.exe` (instalador) | Plataforma principal |
| Windows 10/11 (x64) | `VMVault-0.8.0-portable-win-x64.zip` | Plataforma principal |
| Linux (x86_64) | `VMVault-0.8.0-x86_64.AppImage` / `VMVault-0.8.0-linux-x64.tar.gz` | En desarrollo |
| macOS 12+ | `VMVault-0.8.0-macos-arm64.zip` / `-macos-x64.zip` | Experimental, sin probar en un Mac real. Se adjuntan cuando el CI de macOS termina |

Instrucciones paso a paso: [README](https://github.com/abyssnx/VM-VAULT#descargas) · [English](https://github.com/abyssnx/VM-VAULT/blob/main/README.en.md#downloads). Comprueba las descargas con `SHA256SUMS.txt`.

Los ejecutables **no están firmados** con un certificado de desarrollador, así que Windows SmartScreen y macOS Gatekeeper mostrarán un aviso la primera vez. VM Vault **no ha sido auditado** por terceros.

Lista completa de cambios: [CHANGELOG.md](https://github.com/abyssnx/VM-VAULT/blob/main/CHANGELOG.md).
