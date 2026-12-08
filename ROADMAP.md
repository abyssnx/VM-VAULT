# Roadmap

## Hecho (0.1.0)
Fases 1 a 7 y 10 del plan: arquitectura, bóveda cifrada, interfaz y credenciales, VirtualBox, VMware, organización y conexiones, copias e integración con Windows, instalador.

## Próximo (0.2)
- Vista previa de Markdown renderizada en las notas.
- Desbloqueo opcional con Windows Hello / DPAPI (manteniendo la contraseña maestra como factor de recuperación).
- Atajos para copiar credenciales desde la bandeja y el buscador global.
- Snapshots: crear y restaurar desde VM Vault (VBoxManage snapshot / vmrun snapshot), con confirmación.
- Pruebas de interfaz automatizadas en CI (las actuales son scripts de humo locales).
- Prueba de integración de VMware con una máquina real (hoy solo mocks y detección).

## Más adelante
- Otros hipervisores (Hyper-V, Proxmox VE) mediante nuevos `IHypervisorProvider`.
- Localización a otros idiomas (textos centralizados en `Views/Labels.cs` y XAML).
- Firma de código del instalador y del ejecutable (requiere certificado).
- Auditoría de seguridad externa.
