# Seguridad de VM Vault

VM Vault es un gestor de secretos local. Este documento describe qué protege, cómo y qué no puede proteger. **La aplicación no ha sido auditada por terceros.**

## Hyper-V y PowerShell

El módulo Hyper-V ejecuta `powershell.exe` con scripts constantes. El único valor que se interpola es el identificador de la máquina, después de validarlo como GUID, así que ni los nombres ni las rutas de las VM llegan al analizador de PowerShell. Hay una prueba con un identificador malicioso.

## Modelo de amenazas

| Amenaza | ¿Protegido? | Cómo |
|---|---|---|
| Robo o copia del archivo de la bóveda o de una copia de seguridad | Sí | Todo el contenido cifrado con AES-256-GCM; clave derivada con Argon2id |
| Ataque de diccionario offline contra la bóveda | Mitigado | Argon2id 64 MiB / 3 iteraciones / 4 hilos; la robustez final depende de la contraseña maestra |
| Prueba de contraseñas en la pantalla de desbloqueo | Mitigado | Tras 3 fallos, espera progresiva (1, 2, 4… hasta 30 s) con el formulario deshabilitado. Es un freno de interfaz: se reinicia al reiniciar la aplicación y no protege frente a ataques offline, que dependen de Argon2id |
| Manipulación del archivo (cambiar bytes, intercambiar registros, rebajar parámetros KDF) | Sí (detección) | GCM autenticado; AAD con tipo e id del registro; parámetros KDF ligados a la clave envuelta |
| Acceso a la sesión desatendida | Mitigado | Bloqueo por inactividad, al bloquear Windows (aún no en Linux) y manual; al bloquear se oculta la ventana principal y se cierran el editor de credenciales, los diálogos y la búsqueda rápida |
| Contraseñas olvidadas en el portapapeles | Mitigado | Borrado automático; excluidas del historial y la sincronización del portapapeles de Windows |
| Secretos en logs, argumentos de procesos o archivos temporales | Sí | No hay logs de datos; las herramientas se lanzan con lista de argumentos y nunca con contraseñas |
| Inyección de comandos vía nombres de VM o rutas | Sí | `UseShellExecute=false` + `ArgumentList`; validación de host para SSH/RDP |
| Inyección SQL | Sí | Solo consultas parametrizadas |
| Malware o keylogger en el equipo, procesos con privilegios, volcados de memoria con la bóveda abierta | **No** | Fuera del alcance de cualquier gestor local: con la bóveda desbloqueada, un atacante con control del equipo puede leer la memoria o capturar el teclado |

## Diseño criptográfico

- **Derivación de clave**: Argon2id (biblioteca `Konscious.Security.Cryptography.Argon2`, verificada en las pruebas contra el vector de RFC 9106). Salt aleatorio de 32 bytes. Parámetros por defecto: m = 64 MiB, t = 3, p = 4; se guardan en la cabecera y se validan al abrir.
- **Jerarquía de claves**: una *clave de datos* (DEK) aleatoria de 256 bits cifra todo. La DEK se guarda envuelta con AES-256-GCM bajo la clave derivada de la contraseña maestra (KEK). Los parámetros KDF y la versión forman parte del AAD de la envoltura.
- **Cambio de contraseña maestra**: se verifica la contraseña actual, se genera salt nuevo y se vuelve a envolver la DEK en una transacción. Antes se crea una copia de seguridad. Las copias anteriores siguen abriéndose con la contraseña anterior.
- **Registros**: cada máquina, credencial y categoría es un documento JSON cifrado con AES-256-GCM (nonce aleatorio de 96 bits por cifrado) con AAD `item:<tipo>:<id>`, lo que impide mover o intercambiar registros sin detectarlo. Solo id, tipo y fecha de modificación quedan en claro.
- **Secretos dentro de credenciales** (contraseña, historial, notas privadas) se cifran por segunda vez con contexto propio y permanecen cifrados en memoria hasta que el usuario los copia o los muestra.
- **Detección de reutilización**: HMAC-SHA256 de la contraseña con una subclave derivada por HKDF de la DEK; no es un hash atacable offline sin la DEK.
- **Generador**: `RandomNumberGenerator` (CSPRNG del sistema), sin sesgo de módulo.
- AES-GCM y HMAC proceden de `System.Security.Cryptography` (CNG en Windows, OpenSSL en Linux). No hay algoritmos propios.
- SQLite con `secure_delete=ON` para sobrescribir el contenido borrado.

## Gestión de memoria

- La contraseña maestra se entrega a la bóveda como `char[]` y se convierte a bytes en arrays fijados; ambos se ponen a cero tras derivar la clave.
- **Limitación de Avalonia (0.7.0)**: su `TextBox` en modo contraseña guarda el texto como `string` gestionado (WPF usaba `SecureString`). Esa cadena no puede ponerse a cero: se vacía el control al terminar y queda en memoria hasta que el recolector la reutiliza. El riesgo práctico es el mismo que el de cualquier secreto mostrado o copiado (ver abajo) y solo afecta a un atacante que ya puede leer la memoria del proceso.
- La DEK vive en un array fijado y se pone a cero al bloquear.
- Limitación: .NET no garantiza que no existan copias (por ejemplo, la programación de claves de AES en CNG, cadenas que WPF necesita para mostrar o copiar una contraseña). Mostrar una contraseña crea una cadena gestionada que se descarta a los pocos segundos pero no puede ponerse a cero. El portapapeles de Windows requiere texto en claro mientras dura la copia.

## Portapapeles

- **Windows**: al copiar un secreto se añaden los formatos `ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory = 0` y `CanUploadToCloudClipboard = 0` (API Win32 directa). Pasados N segundos se borra **solo si** el número de secuencia del portapapeles no ha cambiado.
- **Linux y macOS**: portapapeles de Avalonia. Para saber si sigue siendo nuestra copia se guarda un HMAC-SHA256 del texto con una clave aleatoria de la sesión (no el texto); se borra solo si coincide. No hay un mecanismo estándar para excluir el texto de gestores de historial (KDE Klipper, GNOME, etc.): conviene desactivarlos o excluir VM Vault en ellos.
- En todos los sistemas: si copiaste otra cosa, se respeta; también se limpia al bloquear y al salir.

## Linux y macOS (0.7.0, fase 1)

- AES-GCM y HMAC usan OpenSSL (Linux) o el proveedor del sistema (macOS) a través de `System.Security.Cryptography`; Argon2id sigue siendo gestionado.
- La carpeta de datos (`~/.local/share/VMVault` o `Data/` en modo portable) se crea con permisos `0700`.
- El bloqueo por inactividad solo mide la actividad dentro de las ventanas de VM Vault (no hay una API común del sistema); el bloqueo al bloquear la sesión aún no existe en Linux. Ambas cosas se tratan en la fase 2 (D-Bus / logind).
- Instancia única con un archivo de bloqueo en `$XDG_RUNTIME_DIR` (privado del usuario).

## Integración con hipervisores

- No se extraen contraseñas de invitados, discos, memorias ni snapshots.
- Las máquinas VMware cifradas necesitarían pasar la contraseña a `vmrun -vp`; no se admite a propósito.
- La aplicación no modifica ni elimina máquinas virtuales: solo ejecuta las acciones que pides (iniciar, apagar, suspender, abrir).

## Servidores remotos

- VM Vault solo guarda y abre la dirección de la interfaz web; no se conecta al servidor ni envía credenciales. El usuario copia la contraseña desde la credencial y la pega en el navegador.
- Las direcciones solo admiten `http`/`https`; se rechazan URL con usuario o contraseña incrustados (`https://root:clave@…`), espacios y hosts que empiezan por `-`. La URL se vuelve a validar justo antes de abrir el navegador.
- Proxmox y ESXi usan certificados autofirmados por defecto: en el navegador, la advertencia y la decisión quedan en el navegador.
- **API de Proxmox (solo lectura).** El token se guarda como credencial cifrada del servidor. Su secreto se descifra solo para construir la cabecera `Authorization` de las peticiones; esa cabecera es una cadena gestionada que no puede ponerse a cero (misma limitación que mostrar o copiar una contraseña) y no se registra en ningún sitio. Solo se hacen peticiones GET, sin redirecciones. Se recomienda un token con el rol PVEAuditor: VM Vault no necesita más.
- **TLS con Proxmox.** El certificado se verifica siempre. Si el sistema no confía en él, VM Vault muestra su huella SHA-256 y, solo si el usuario la confirma, guarda esa huella en el registro del servidor y acepta exactamente ese certificado para ese servidor. Un certificado distinto vuelve a preguntar. Nunca se desactiva la validación de forma general.

## Ejecutables sin firma digital

- El instalador y los ejecutables no llevan firma de código porque no se ha pagado un certificado (en macOS solo hay una firma ad hoc, que no identifica al autor). El sistema no puede verificar el editor ni detectar por sí mismo un archivo modificado.
- `SHA256SUMS.txt` detecta descargas dañadas o alteradas por el camino. No protege si alguien compromete la cuenta o la release de GitHub, porque podría cambiar también las sumas.
- La falta de firma no afecta al cifrado de la bóveda.

## Importación y exportación

- La exportación es siempre la bóveda cifrada. No hay exportación en claro.
- La importación CSV avisa de que el archivo contiene contraseñas en texto plano y recomienda borrarlo; antes de importar se crea una copia de seguridad.

## Informar de vulnerabilidades

**No abras un issue público.** Usa el [aviso privado de seguridad de GitHub](https://github.com/abyssnx/VM-VAULT/security/advisories/new) (pestaña *Security → Report a vulnerability*).

Incluye la versión, el sistema operativo, los pasos para reproducirlo y el impacto que esperas. No adjuntes bóvedas reales ni credenciales: si hace falta un archivo, crea una bóveda de prueba en modo portable.

Es un proyecto personal mantenido en el tiempo libre: el objetivo es responder en 7 días y publicar la corrección lo antes posible, coordinando contigo la divulgación. Solo recibe correcciones la última versión publicada.

*English: please report vulnerabilities privately through GitHub's "Report a vulnerability" form, not in public issues.*
