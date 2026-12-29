# Changelog

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/). Versionado semántico.

## [Sin publicar]

## [0.8.1] - 2026-12-29

Nuevo nombre del creador y aviso de aplicación sin firma. El formato de la bóveda no cambia (esquema v2).

### Añadido
- **Aviso de aplicación sin firma digital** en *Configuración → Acerca de*, en una página del instalador, en los README y en `SECURITY.md`: qué implica no haber pagado un certificado de firma de código y cómo comprobar la descarga.

### Cambiado
- El creador pasa a ser **Abyss** en la licencia, el instalador, las propiedades del ejecutable y la documentación. El identificador interno de la barra de tareas no cambia, para conservar los iconos ya anclados.

## [0.8.0] - 2026-12-22

Barra lateral a medida y ventanas que siempre caben en la pantalla. El formato de la bóveda no cambia respecto a 0.7.0 (esquema v2).

### Añadido
- **Barra lateral a medida** (Configuración → Personalización y asistente de primer inicio): todos los apartados se pueden mostrar u ocultar, incluidos Inicio, Todas las máquinas y los de cada hipervisor (VMware, VirtualBox, Hyper-V, WSL, Docker, Servidores/Proxmox). Configuración siempre queda visible. Cada apartado se sube o baja con flechas y el orden se guarda; «Restablecer» vuelve al orden original con todo visible. Ocultar un apartado no borra datos ni desactiva el módulo del hipervisor (sus máquinas siguen en «Todas las máquinas»).
- Los separadores de la barra lateral se colocan solos entre grupos al reordenar, y los apartados que añadan versiones futuras aparecen junto a su vecino original sin deshacer el orden del usuario.
- Si la página inicial queda oculta, se abre Inicio o, si también está oculta, el primer apartado visible.

### Corregido
- **Ventana más grande que la pantalla en portátiles**: con escalado de Windows del 125–150 % la ventana principal (1280×800) no cabía, la barra de título quedaba fuera y no se podía minimizar, maximizar ni cerrar. Ahora cada ventana se ajusta al área de trabajo de la pantalla donde se abre: la principal se abre maximizada si su tamaño por defecto no cabe, el tamaño mínimo se reduce si hace falta, la barra de título siempre queda visible, y el asistente de personalización y la creación de laboratorio muestran una barra de desplazamiento en vez de salirse por abajo.

### Cambiado
- **CI**: los paquetes de la release se suben directamente a ella, sin depender de la cuota de almacenamiento de artefactos de GitHub Actions. Las compilaciones de prueba de los PR se conservan 3 días (antes 14) y en `main` ya no se guardan.

## [0.7.0] - 2026-12-10

Fase 1 del soporte multiplataforma (la interfaz pasa de WPF a Avalonia UI y Windows conserva las mismas funciones), apartado «Servidores» con inventario de Proxmox VE y preparación para publicar el repositorio. La bóveda pasa al esquema v2 al desbloquearla con esta versión; las versiones anteriores ya no podrán abrirla (ver «Cambiado»).

### Añadido
- **Preparación para repositorio público**: licencia MIT, README en español e inglés con sección de descargas e instrucciones para Windows, Linux y macOS, `CONTRIBUTING.md`, plantillas de issues y de PR, y canal privado para informar de vulnerabilidades en `SECURITY.md`.
- **Workflow de release**: al subir una etiqueta `vX.Y.Z`, el CI compila el instalador y la portable de Windows, AppImage y tar.gz de Linux y `VM Vault.app` para macOS (Apple Silicon e Intel), calcula `SHA256SUMS.txt` y crea un **borrador** de release. El paquete de macOS es experimental (sin probar en un Mac real, solo firma ad hoc).
- La licencia se incluye como `LICENSE.txt` en el instalador y en todos los paquetes.
- **Apartado «Servidores»** en la barra lateral para hosts remotos que se administran por navegador: Proxmox VE, Proxmox Backup Server, VMware ESXi, VMware vCenter, XCP-ng / Xen Orchestra, cortafuegos (pfSense, OPNsense…), NAS y cualquier otra consola web.
  - «Añadir servidor…»: tipo, nombre e IP, hostname o URL. Con solo la IP se construye la dirección habitual del producto (Proxmox VE `https://IP:8006`, Backup Server `:8007`, ESXi y vCenter `https://IP/ui/`) y se muestra antes de guardar.
  - Botón «Abrir interfaz web» en la ficha, en el listado (icono de globo) y en el menú contextual; el uso queda en «Últimas máquinas utilizadas».
  - La ficha muestra tipo, dirección que se abre (copiable), credenciales, notas y categorías; oculta Red, Hardware, Snapshots y los controles de encendido, que no aplican.
  - Las credenciales nuevas de un servidor se rellenan como acceso web (URL, puerto y usuario habitual: `root` en Proxmox y ESXi, `administrator@vsphere.local` en vCenter). La contraseña siempre la introduce el usuario.
  - Los servidores se cuentan aparte en Inicio (no suman en «Total de máquinas») y no aparecen en «Todas las máquinas»; sí en Favoritos, búsqueda y Ctrl+K.
- **Inventario de Proxmox VE por API (solo lectura)**: pestaña «Máquinas» en la ficha de un servidor Proxmox VE.
  - «Añadir token de API…» guarda el token como credencial cifrada del servidor (nuevo tipo de cuenta «Token de API»: usuario `usuario@realm!nombre`, contraseña el secreto), con instrucciones para crearlo con el rol PVEAuditor.
  - «Leer máquinas» consulta `/version` y `/cluster/resources` y crea o actualiza una ficha por VM (QEMU) y contenedor (LXC): nombre, estado, nodo, vCPU, RAM y disco. Las plantillas se omiten.
  - Las fichas leídas aparecen en la pestaña del servidor y en «Todas las máquinas», con credenciales y notas propias. Si una máquina desaparece de Proxmox se marca «No encontrada»; nunca se borra.
  - Botón «Consola» (ficha, listado y menú contextual): abre la consola noVNC de la máquina en la interfaz web de Proxmox.
  - Certificado autofirmado: VM Vault muestra la huella SHA-256 y, si la confirmas, confía solo en ese certificado y solo para ese servidor («Olvidar» lo retira).
- La aplicación arranca en **Linux** (verificado en X11/Xvfb): bóveda, inventario manual, credenciales, portapapeles con borrado automático, búsqueda rápida, bloqueo, copias y configuración. Hyper-V y WSL solo se registran en Windows; VirtualBox, VMware y Docker se registran, pero la localización de sus herramientas en Linux (`VBoxManage`, `vmrun`, `docker`) llega en la fase 2, así que de momento aparecen como no detectados.
- Carpeta de datos con permisos `0700` en Linux y macOS.
- CI: trabajo de Linux (pruebas y publicación `linux-x64`) y telemetría de Avalonia y de la CLI de .NET desactivadas.
- `tools/ui-run.sh` para probar la interfaz en modo portable en Linux.
- 20 pruebas nuevas: portapapeles (borrado, respeto de una copia posterior, limpieza al bloquear), validación de destinos SSH/web y rutas con espacios, permisos de la carpeta de datos.

### Cambiado
- **Esquema de la bóveda v2**: los registros pueden usar `Hypervisor = Server`/`Proxmox`, `ServerType`, `ParentServerId`, `Node`, `PinnedCertificate` y el tipo de cuenta `ApiToken`. Al desbloquear una bóveda v1 se marca como v2 sin tocar los registros; las versiones anteriores la rechazan con un mensaje claro en lugar de fallar al leer un servidor. Verificar una copia de seguridad no la modifica.
- **Interfaz en Avalonia UI 12** (MIT) en lugar de WPF. Mismas páginas, diálogos, atajos, temas, colores de acento, densidad y tamaño. Iconos Fluent (FluentIcons.Avalonia) en lugar de Segoe MDL2.
- **Nuevo proyecto `VMVault.Presentation`** (net10.0, sin dependencias de interfaz): servicios y view models separados de las vistas. Las funciones propias de cada sistema (portapapeles, inactividad, bloqueo de sesión, arranque automático, conexiones, diálogos) van detrás de interfaces con una implementación para Windows y otra genérica.
- Todos los proyectos salvo la aplicación pasan de `net10.0-windows` a `net10.0`; las pruebas se ejecutan también en Linux.
- La contraseña maestra y las contraseñas de los diálogos se entregan a los servicios como `char[]` que se ponen a cero tras usarlos (antes `SecureString`, que no existe en Avalonia).
- `tools/IconGen` renderiza el logotipo de `Themes/Brand.axaml` con Avalonia sin ventana (funciona en Windows, Linux y macOS).
- Mensajes al copiar: «Contraseña en el portapapeles. Se borrará en N s.».

### Corregido
- La instancia única no funcionaba fuera de Windows (los mutex con nombre de .NET no se comparten entre procesos allí): ahora usa un archivo de bloqueo por usuario.

### Seguridad
- **Conexión SSH con Windows Terminal**: el nombre de usuario solo admite caracteres de cuentas reales (letras, dígitos y `. _ - \ $ @`). Antes, un `;` en el usuario se interpretaba en `wt.exe` como separador de comandos y podía abrir otro programa (revisión previa a la publicación, [docs/revision-seguridad-2026-12.md](docs/revision-seguridad-2026-12.md)).
- La búsqueda de `ssh.exe`, `wt.exe` y `xdg-open` ignora las entradas relativas del `PATH`; `mstsc.exe` se abre siempre desde `System32`.
- `.gitignore` excluye bóvedas (`*.vmvault`), copias (`*.vmvbak`) y la carpeta `Data/` del modo portable.
- Cliente de Proxmox de solo lectura: solo peticiones GET, sin redirecciones, TLS siempre verificado (o certificado fijado por el usuario) y mensajes de error sin el token.
- Las direcciones de servidor solo admiten `http`/`https` y rechazan usuario o contraseña dentro de la URL, espacios y hosts que empiezan por `-`.

## [0.6.0] - 2026-12-09

### Añadido
- **Informe de salud de la bóveda** en Inicio (#1): porcentaje de credenciales sin problemas y lista de débiles, reutilizadas, caducadas, sin contraseña, que caducan en 14 días o sin cambiar en un año; avisos de copia de seguridad antigua y bloqueo automático desactivado. Cada línea abre Credenciales filtradas. No descifra contraseñas.
- **Snapshots** (#2): crear y restaurar desde la ficha en VirtualBox y VMware. Restaurar pide confirmación y requiere la máquina apagada o suspendida. VM Vault no elimina snapshots.
- **Plantillas de laboratorio** (#3): Active Directory, Pentesting, Firewall y red, y Análisis de malware. Crean las fichas manuales y sus cuentas habituales sin contraseña.

## [0.5.0] - 2026-12-09

### Añadido
- **Módulo WSL** (`wsl.exe`): distribuciones con estado, versión e IP (solo si están en ejecución). Abrir consola y detener (`--terminate`). Se omiten las distribuciones internas de Docker Desktop.
- **Módulo Docker** (CLI `docker`): contenedores con imagen, estado, redes, MAC e IP. Iniciar/reanudar, detener, pausar y abrir `sh` en una consola.

### Cambiado
- La barra lateral oculta el apartado de un hipervisor que no está instalado y no tiene máquinas guardadas (sigue apareciendo en Inicio con el motivo).

## [0.4.0] - 2026-12-09

### Añadido
- **Hipervisores como módulos activables** (Configuración → Personalización y asistente): cada hipervisor se puede desactivar. Un módulo desactivado no se consulta y se ocultan su apartado y sus máquinas; las fichas y credenciales se conservan.
- **Módulo Hyper-V** mediante el módulo oficial de PowerShell (`Get-VM`, `Start-VM`, `Stop-VM`, `Save-VM`) y `vmconnect` para la consola. Requiere pertenecer al grupo local «Administradores de Hyper-V»; si no, se indica en el inicio.

## [0.3.0] - 2026-12-09

### Añadido
- **Interfaz personalizable** (Configuración → Personalización): tema, color de acento (7 colores o el de Windows), densidad normal o compacta, tamaño de la interfaz (90–125 %), página al desbloquear, vista de máquinas (tabla o tarjetas) y secciones visibles de la barra lateral. Los cambios se aplican al momento.
- **Asistente de primer inicio** con tres estilos de partida (Panel general, Técnico y Credenciales primero). Se muestra una vez tras desbloquear y puede abrirse de nuevo desde Configuración.

## [0.2.1] - 2026-12-09

### Cambiado
- Color de marca propio (azul VM Vault) en botones principales, casillas, foco de campos y selectores, en lugar del color de énfasis de Windows.
- Listado de máquinas: hipervisor como etiqueta, estado con indicador de color, fila resaltada al pasar el ratón y al seleccionar.
- Textos guía en los campos de búsqueda y filtro; mensajes cuando una lista está vacía.
- Tema «Oscuro / Claro» en español; estado «Sin estado» para máquinas manuales; «1 máquina» en singular; subtítulo de la ficha sin separadores sobrantes.

## [0.2.0] - 2026-12-09

### Añadido
- Búsqueda rápida con Ctrl+K: localizar credenciales y máquinas y copiar la contraseña (Intro), el usuario (Ctrl+U) o abrir la ficha (Ctrl+O).
- Espera progresiva tras 3 intentos fallidos de contraseña maestra (1, 2, 4… hasta 30 s).
- CI en GitHub Actions: pruebas, dependencias vulnerables, instalador y versión portable en cada push.
- Pruebas de compatibilidad: una bóveda de esquema v1 (formato 0.1.0) sigue abriéndose y un esquema futuro se rechaza sin modificar el archivo. 37 pruebas.

### Cambiado
- Al bloquear la bóveda se cierran todas las ventanas secundarias (editor de credenciales, diálogos), no solo la principal.
- Los valores fuera de rango en Configuración se ajustan y se avisa al usuario.
- Elementos de la barra lateral con nombre accesible (lectores de pantalla y UI Automation).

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
