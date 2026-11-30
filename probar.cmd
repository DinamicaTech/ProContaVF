@echo off
rem Compila y ejecuta las pruebas automáticas (docs/plataforma/entrega.md; regla «Pruebas» de docs/global-rules.md).
rem   probar.cmd                  batería completa, también las pruebas que usan una copia de la BD Access
rem   probar.cmd sinbd            solo las pruebas que no tocan Access
rem   probar.cmd area Norma43     solo las pruebas de esas áreas (varias separadas por comas)
rem   probar.cmd cambios          las áreas afectadas por los cambios de la rama (batería completa si toca código compartido)
rem   probar.cmd cambios sinbd    lo mismo, sin las pruebas de Access
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0probar.ps1" %*
exit /b %errorlevel%
