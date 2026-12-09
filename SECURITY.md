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
| Acceso a la sesión desatendida | Mitigado | Bloqueo por inactividad, al bloquear Windows y manual; al bloquear se oculta la ventana principal y se cierran el editor de credenciales, los diálogos y la búsqueda rápida |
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
- AES-GCM y HMAC proceden de `System.Security.Cryptography` (CNG de Windows). No hay algoritmos propios.
- SQLite con `secure_delete=ON` para sobrescribir el contenido borrado.

## Gestión de memoria

- La contraseña maestra se lee del `PasswordBox` como `SecureString` y se convierte a bytes en arrays fijados que se ponen a cero tras derivar la clave.
- La DEK vive en un array fijado y se pone a cero al bloquear.
- Limitación: .NET no garantiza que no existan copias (por ejemplo, la programación de claves de AES en CNG, cadenas que WPF necesita para mostrar o copiar una contraseña). Mostrar una contraseña crea una cadena gestionada que se descarta a los pocos segundos pero no puede ponerse a cero. El portapapeles de Windows requiere texto en claro mientras dura la copia.

## Portapapeles

Al copiar un secreto se añaden los formatos `ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory = 0` y `CanUploadToCloudClipboard = 0`. Pasados N segundos se borra **solo si** el número de secuencia del portapapeles no ha cambiado (si copiaste otra cosa, se respeta). También se limpia al bloquear y al salir.

## Integración con hipervisores

- No se extraen contraseñas de invitados, discos, memorias ni snapshots.
- Las máquinas VMware cifradas necesitarían pasar la contraseña a `vmrun -vp`; no se admite a propósito.
- La aplicación no modifica ni elimina máquinas virtuales: solo ejecuta las acciones que pides (iniciar, apagar, suspender, abrir).

## Importación y exportación

- La exportación es siempre la bóveda cifrada. No hay exportación en claro.
- La importación CSV avisa de que el archivo contiene contraseñas en texto plano y recomienda borrarlo; antes de importar se crea una copia de seguridad.

## Informar de vulnerabilidades

Proyecto privado. Abre un issue privado en el repositorio o contacta con el propietario.
