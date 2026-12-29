## VM Vault 0.8.1

El creador de VM Vault pasa a figurar como **Abyss**, y la aplicación explica que sus ejecutables no están firmados. No cambia ninguna función.

### Cambios
- **Creador: Abyss** en el instalador, las propiedades del ejecutable, la licencia y la documentación. Los iconos anclados a la barra de tareas se conservan.
- **Aviso de aplicación sin firma digital** en una página nueva del instalador, en *Configuración → Acerca de* y en la documentación: qué implica y cómo comprobar la descarga.

### Antes de actualizar
- **Desde 0.7.0 o 0.8.0**: el formato de la bóveda no cambia. Instala encima y sigue trabajando.
- **Desde 0.6.0 o anterior**: la bóveda pasa al **esquema v2** la primera vez que la desbloqueas, y **las versiones anteriores a 0.7.0 ya no podrán abrirla**. Haz antes una copia de seguridad desde *Copias de seguridad*.
- Actualizar o desinstalar nunca borra la bóveda (`%LOCALAPPDATA%\VMVault`).

### Descargas

| Sistema | Archivo | Estado |
|---|---|---|
| Windows 10/11 (x64) | `VMVault-Setup-0.8.1.exe` (instalador) | Plataforma principal |
| Windows 10/11 (x64) | `VMVault-0.8.1-portable-win-x64.zip` | Plataforma principal |
| Linux (x86_64) | `VMVault-0.8.1-x86_64.AppImage` / `VMVault-0.8.1-linux-x64.tar.gz` | En desarrollo |
| macOS 12+ | `VMVault-0.8.1-macos-arm64.zip` / `-macos-x64.zip` | Experimental, sin probar en un Mac real. Se adjuntan cuando el CI de macOS termina |

Instrucciones paso a paso: [README](https://github.com/abyssnx/VM-VAULT#descargas) · [English](https://github.com/abyssnx/VM-VAULT/blob/main/README.en.md#downloads). Comprueba las descargas con `SHA256SUMS.txt`.

Los ejecutables **no están firmados** con un certificado de desarrollador, así que Windows SmartScreen y macOS Gatekeeper mostrarán un aviso la primera vez. VM Vault **no ha sido auditado** por terceros.

Lista completa de cambios: [CHANGELOG.md](https://github.com/abyssnx/VM-VAULT/blob/main/CHANGELOG.md).
