## Qué cambia

## Cómo se ha probado
- [ ] `dotnet test`
- [ ] Interfaz en modo portable (`tools/ui-run.ps1` o `tools/ui-run.sh`)
- [ ] Con un hipervisor real (indica cuál y versión) / solo pruebas simuladas

## Lista de comprobación
- [ ] Sin secretos ni datos reales en código, pruebas, capturas o logs
- [ ] Procesos externos con `IProcessRunner` y sin contraseñas en argumentos
- [ ] `CHANGELOG.md` actualizado (y `SECURITY.md` / `ARCHITECTURE.md` si aplica)
- [ ] Si cambia el formato de la bóveda: versión de esquema, migración y prueba
