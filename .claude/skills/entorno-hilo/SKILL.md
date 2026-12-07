---
name: entorno-hilo
description: Prepara y desmonta el entorno de trabajo de un hilo en el equipo del propietario (carpeta o worktree propio, copia de la BD de pruebas, compilar, arrancar ProContaVF y limpiar al terminar). Úsala antes de tocar código, compilar, pasar pruebas o abrir el programa en C:\Docs\Codigo, y al acabar el trabajo del hilo.
---

# Entorno de un hilo

Procedimiento para trabajar en el equipo del propietario (Windows) sin pisar a otros hilos. Las decisiones que lo motivan están en `docs/gestion-del-desarrollo.md`; si algo de aquí contradice a ese nodo o a `docs/global-rules.md`, mandan ellos y hay que corregir esta skill en la misma PR.

`<tema>` es un nombre corto del trabajo del hilo, en minúsculas y con guiones (p. ej. `cuentas-bancarias`).

## Al empezar

1. **Carpeta propia.** Nunca trabajes en `C:\Docs\Codigo\ProContaVF`: la comparten varios hilos y solo se usa para crear worktrees y para ponerla al día (pull) tras fusionar. Tu carpeta va siempre en `C:\Docs\Codigo\ProContaVF-Hilos\<tema>`, nunca suelta en `C:\Docs\Codigo` ni dentro del clon (en `C:\Docs\Codigo` solo quedan `ProContaVF`, `ProContaVF-Hilos` y `ProContaVF-revisiones`). Créala desde el clon:
   ```
   cd /d C:\Docs\Codigo\ProContaVF
   git fetch origin
   git worktree add C:\Docs\Codigo\ProContaVF-Hilos\<tema> -b <rama del hilo> origin/main
   ```
   Si la rama ya existe en el remoto, usa `git worktree add C:\Docs\Codigo\ProContaVF-Hilos\<tema> <rama>`.
2. **Copia de la BD de pruebas.** Nunca abras la BD real (`C:\Docs\ProConta\datos`). Copia la BD de pruebas más reciente de `C:\Docs\ProContaVF-validacion` a `C:\Docs\ProContaVF-validacion\copias-<tema>\ProConta-<tema>-01.accdb` y trabaja sobre la copia. Si el cambio toca el esquema, haz una copia nueva (`-02`, `-03`…) en vez de reutilizar una ya migrada.
3. **Espacio en disco.** Si C: tiene poco espacio libre, trabaja en `D:\Docs\Codigo\...` y deja las copias en `D:\Docs\ProContaVF-validacion`. No toques nunca `D:\Deporwin`.

## Compilar, probar y arrancar

1. **Cierra antes de compilar.** Cierra las instancias de pruebas de `ProContaVF.exe` y los procesos de prueba que hayas lanzado tú; no hace falta preguntar. Nunca cierres la de producción, la que corre desde `C:\Docs\ProConta`: es el programa con el que trabaja el propietario. Este comando cierra todas menos esa:
   ```
   powershell -NoProfile -Command "Get-Process ProContaVF -ErrorAction SilentlyContinue | Where-Object { $_.Path -and -not $_.Path.StartsWith('C:\Docs\ProConta\', [StringComparison]::OrdinalIgnoreCase) } | Stop-Process -Force"
   ```
2. **Compila** desde tu carpeta con `compilar.cmd` (Release x64).
3. **Pruebas.** Solo las de tu cambio: `probar.cmd cambios` o `probar.cmd area <Área>`. La batería completa (`probar.cmd` sin argumentos) solo cuando el propietario la pide (regla «Pruebas»).
4. **Arranca** con tu copia: `ejecutar.cmd --bd "C:\Docs\ProContaVF-validacion\copias-<tema>\ProConta-<tema>-01.accdb"`. Operador Ronald, contraseña vacía.
5. **Si el propietario va a probar**, dile la ruta de `ejecutar.cmd` de tu carpeta y la de la copia de la BD, todo ello en una sola línea de comando lista para copiar y pegar, nunca el ejecutable por un lado y la BD por otro:
   ```
   C:\Docs\Codigo\ProContaVF-Hilos\<tema>\ejecutar.cmd --bd "C:\Docs\ProContaVF-validacion\copias-<tema>\ProConta-<tema>-01.accdb"
   ```

## Al terminar

Cuando la PR esté fusionada o descartada:

1. Cierra `ProContaVF.exe` y tus procesos de prueba.
2. Borra tu worktree desde el clon compartido con `git worktree remove` (no borres la carpeta a mano) y pon el clon al día. Si la carpeta está bloqueada, ejecuta antes `dotnet build-server shutdown`:
   ```
   cd /d C:\Docs\Codigo\ProContaVF
   git worktree remove C:\Docs\Codigo\ProContaVF-Hilos\<tema>
   git worktree prune
   git pull
   ```
3. Borra tus copias de BD (`C:\Docs\ProContaVF-validacion\copias-<tema>`), salvo las copias de la BD de producción: esas se quedan y lo dices en el informe final.
4. Si una carpeta queda bloqueada por un proceso colgado, no fuerces: déjala, dilo en el informe final y queda para después de reiniciar el equipo.
5. Di en el informe final qué has borrado y qué queda.

## No hagas nunca

- Trabajar, compilar o dejar cambios sin fusionar en `C:\Docs\Codigo\ProContaVF`.
- Abrir o copiar encima de la BD de producción, ni subir ficheros `.accdb` o `.mdb` al repositorio.
- Borrar carpetas o copias de otro hilo. La limpieza general es el procedimiento «Limpiar carpetas de pruebas» de `docs/gestion-del-desarrollo.md` y siempre pide antes el OK del propietario.
