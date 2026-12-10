# Revisión de seguridad previa a la publicación (diciembre de 2026)

Revisión interna hecha antes de abrir el repositorio. **No es una auditoría independiente.** Base: rama del PR 6 (0.7.0 + Servidores/Proxmox).

## Alcance

| Área | Qué se revisó |
|---|---|
| Bóveda | `VaultStore`, `VaultKeyring`, `Crypto`: consultas SQL, archivos temporales, reemplazo atómico, PRAGMA |
| Portapapeles | `ClipboardService`, `WindowsClipboard`, `AvaloniaClipboard` |
| Procesos externos | `ProcessRunner`, proveedores de hipervisores, `WindowsConnectionLauncher`, `UnixConnectionLauncher` |
| Red | `ProxmoxClient` (TLS, redirecciones, token), `ServerWeb` |
| Historial de Git | Las 283 versiones de archivo de todas las ramas y los autores de los commits |

## Hallazgos y correcciones

| # | Severidad | Hallazgo | Estado |
|---|---|---|---|
| 1 | Media | **Inyección de comandos en Windows Terminal.** `wt.exe` interpreta `;` como separador de comandos en su propia línea de comandos, aunque los argumentos se pasen con `ArgumentList`. Un usuario SSH como `x; new-tab cmd /c …` (por ejemplo, llegado por una importación CSV) habría abierto otro programa al pulsar «Conectar por SSH». | Corregido: el usuario SSH solo admite letras, dígitos y `. _ - \ $ @`, y no puede empezar por `-`. Pruebas añadidas. |
| 2 | Baja | **Búsqueda de ejecutables en entradas relativas del PATH.** Una entrada como `.` en `PATH` hacía que `ssh.exe`/`wt.exe` se buscaran en el directorio de trabajo. | Corregido en Windows y Linux/macOS: solo se usan rutas absolutas. `mstsc.exe` se abre siempre desde `System32`. |
| 3 | Informativa | **Correo personal en el historial.** Los 4 commits fusionados desde la web de GitHub (#1 a #4) llevan como autor el correo personal del propietario en lugar de la dirección `noreply`. | Pendiente de decisión del propietario (ver abajo). |

## Sin hallazgos

- **SQL**: todas las consultas usan parámetros (`$k`, `$id`…); el único SQL sin parámetros son PRAGMA y DDL constantes.
- **Bóveda**: `secure_delete=ON`, `journal_mode=DELETE`, sin pool de conexiones; escritura de copias con archivo temporal + `File.Move` atómico; no hay archivos temporales con contenido descifrado.
- **Portapapeles**: los secretos se marcan como excluidos del historial y de la nube en Windows; solo se borra si el contenido sigue siendo nuestro (número de secuencia en Windows, HMAC con clave de sesión en Linux/macOS); se limpia al bloquear y al salir.
- **Procesos**: `UseShellExecute=false` + `ArgumentList` en todas las herramientas; las contraseñas nunca se pasan como argumento; host validado antes de SSH/RDP; las URL solo pueden ser `http`/`https` (la única llamada con `UseShellExecute=true`).
- **Proxmox**: solo GET, sin redirecciones, TLS verificado o certificado fijado por huella SHA-256 por servidor, token fuera de los mensajes de error.
- **Historial de Git**: sin tokens, claves privadas, credenciales, bóvedas reales ni rutas personales. Las IP y rutas que aparecen (`10.0.0.5`, `C:\Users\x\…`) son datos inventados de las pruebas. `tests/VMVault.Tests/Fixtures/vault-v1.vmvault` es una bóveda de prueba con contraseña de prueba.
- **.gitignore**: ahora ignora `*.vmvault`, `*.vmvbak` y `Data/` (salvo los fixtures de pruebas) para evitar subir una bóveda por error.

## Decisión pendiente: correo en el historial

El correo personal aparece en los metadatos de 4 commits de `main`. Al hacer público el repositorio será visible para cualquiera. Opciones:

1. **Aceptarlo**: no es un secreto, pero queda expuesto a spam y scraping.
2. **Reescribir el historial** de `main` (por ejemplo con `git filter-repo --mailmap`) sustituyendo el correo por `229635712+abyssnx@users.noreply.github.com`, y forzar el push. Cambia los identificadores de todos los commits desde #1 y obliga a rehacer las ramas abiertas. Debe hacerse **antes** de publicar.

Para que no vuelva a pasar: GitHub → *Settings → Emails* → activar **Keep my email addresses private** y **Block command line pushes that expose my email**. Las fusiones hechas desde la web usarán entonces la dirección `noreply`.

## Limitaciones que siguen vigentes

Las de [SECURITY.md](../SECURITY.md): sin protección frente a malware o procesos privilegiados con la bóveda abierta, cadenas gestionadas que no pueden ponerse a cero al mostrar o copiar, ejecutables sin firma.
