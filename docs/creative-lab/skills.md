---
title: SKILLS
depends_on: [global-rules, gestion-del-desarrollo]
status: idea
threads:
  - 2026-12-06 09:20 · Valorar skills externas para el proyecto | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5GSTNEKQ9njUB5Xj6d7dg5QS
---
## Summary
Valorar si conviene que los hilos de Claude que trabajan en el proyecto usen «skills» (procedimientos empaquetados que un hilo carga solo cuando los necesita): importadas de catálogos externos como skills.sh, o propias del proyecto, sin generar sobrecarga.
**Valoración (2026-12-06):** hoy el repositorio no tiene ninguna skill propia; los hilos solo usan las que trae Claude de serie. En los catálogos externos no hay nada de fiscalidad española y casi todo es de desarrollo web; lo único aprovechable por tema son los paquetes oficiales de Microsoft para .NET (WinForms, MSBuild, diagnóstico, pruebas). Importar tiene un riesgo real de seguridad. **Decidido (2026-12-06):** no se importa nada en bloque y ningún hilo instala skills externas por su cuenta (Project rule «Skills externas»); de skills propias se hará primero una sola de prueba, el entorno de un hilo, a partir del nodo gestion-del-desarrollo; los paquetes de Microsoft solo se leerán para pasar a las reglas lo que aporte algo. Sigue siendo una idea hasta que el propietario diga de ejecutar la skill de prueba y la lectura.

## Decisions
- 2026-12-06 09:20 · Creado como idea en el laboratorio, a petición del propietario. No se instala ni se construye nada mientras sea una idea.
- 2026-12-06 09:35 · Respuestas del propietario: de skills propias, solo una de prueba (el entorno de un hilo) y el resto se decide al ver si los hilos la usan bien; los paquetes de Microsoft (dotnet/skills) no se instalan, solo se leen y lo que aporte algo se propone para las reglas del proyecto; ningún hilo instala skills externas por su cuenta (Project rule «Skills externas», global-rules 2026-12-06 09:35). Cuando se cree un fichero de skill, el hilo da al propietario su ruta completa para que lo revise.
- 2026-12-06 09:35 · Los procedimientos de los hilos tienen desde hoy nodo propio, gestion-del-desarrollo (borrador). La skill de prueba partirá de su apartado «Entorno de un hilo» y no duplicará el texto: el procedimiento se escribe en un solo sitio.

## Requirements
- 2026-12-06 09:12 · idea: Importación de Skills externas que puedan ayudar al proyecto.
- 2026-12-06 09:12 · Por ejemplo, desde el repositorio https://www.skills.sh/
- 2026-12-06 09:12 · Tampoco se trata de generar una sobre-carga de skills, simplemente ver si alguna nos puede aportar utilidad.
- 2026-12-06 09:12 · Valora también si tiene sentido hacerlo.
- 2026-12-06 09:20 · [answered 2026-12-06 09:27] question: ¿Se crean skills propias del proyecto con los procedimientos repetidos? Opciones: (a) sí, las cuatro propuestas en el debate (entorno del hilo, probar en pantalla, instalar en producción, cambio de esquema), y se adelgaza la memoria del proyecto; (b) solo una de prueba (entorno del hilo) y se decide el resto al ver si los hilos la usan bien; (c) no, se queda todo como está. Recomendación: (b).
- 2026-12-06 09:20 · [answered 2026-12-06 09:27] question: ¿Se prueban los paquetes oficiales de Microsoft (dotnet/skills: WinForms y MSBuild)? Opciones: (a) sí, tras leer su contenido, copiados al repositorio en una versión fija y durante un periodo de prueba; (b) no por ahora; (c) solo leerlos y pasar a las reglas del proyecto lo que aporte algo. Recomendación: (c).
- 2026-12-06 09:20 · [answered 2026-12-06 09:27] question: ¿Se adopta como regla que ningún hilo instala skills externas por su cuenta (solo las que estén en el repositorio con el OK del propietario)? Opciones: (a) sí, como Project rule; (b) no hace falta. Recomendación: (a).
- 2026-12-06 09:27 · answer: skills propias con los procedimientos repetidos → b) solo una de prueba (entorno del hilo) y se decide el resto al ver si los hilos la usan bien.
- 2026-12-06 09:27 · answer: paquetes oficiales de Microsoft (WinForms y MSBuild) → c) solo leerlos y pasar a las reglas del proyecto lo que aporte algo.
- 2026-12-06 09:27 · answer: regla de que ningún hilo instala skills externas por su cuenta → a) sí, como Project rule.
- 2026-12-06 09:27 · Si se crea algún fichero de skill, dame la ruta completa para pegarles un vistazo

## Debate
- **Qué es una skill.** Una carpeta con un fichero de instrucciones (SKILL.md) y, si hace falta, scripts. El hilo ve solo su nombre y una línea de descripción, y carga el resto cuando la tarea lo pide. Es la diferencia con `AGENTS.md`, las reglas globales y la memoria del proyecto, que todo hilo lee enteros siempre. Las skills de un proyecto viven en el repositorio, en `.claude/skills/<nombre>/`, y quedan versionadas como el resto.
- **Qué se usa hoy.** El repositorio no tiene `.claude/skills` ni nada parecido. Los hilos traen de serie unas cuantas skills de Anthropic (revisión de código, revisión de seguridad, Excel, PDF, Word, uso del ordenador) y las usan sin que el propietario lo vea. Los procedimientos propios están repartidos: `AGENTS.md`, `docs/global-rules.md`, los guiones de la raíz (`compilar.cmd`, `probar.cmd`, `instalar.cmd`) y la memoria del proyecto, cuyo índice pasa ya de 30 KB, más de lo que un hilo carga con seguridad al empezar.
- **Qué hay en skills.sh.** Es un directorio de Vercel: lista skills publicadas en repositorios de GitHub y las instala con una orden (`npx skills add <propietario/repositorio>`). Lo más instalado es diseño web y móvil, vídeo, automatización de redes sociales y métodos genéricos de trabajo. Consultado el 2026-12-06:
  - Fiscalidad o contabilidad española: nada útil. El conocimiento del dominio del proyecto está en `docs/` y en las pruebas de paridad con ProConta, y ahí debe seguir.
  - .NET oficial (dotnet/skills, del equipo de .NET de Microsoft): paquetes dotnet-winforms, dotnet-msbuild (fallos y rendimiento de compilación), dotnet-diag (rendimiento y depuración), dotnet-test, dotnet-data (centrado en Entity Framework, que no usamos), dotnet-upgrade. Nada sobre Access ni OleDb. Solo se ha leído su descripción, no su contenido.
  - .NET de terceros (managedcode, wshaddix, novotnyllc…): consejos genéricos de WinForms con muy pocas instalaciones (74 la consultada). No aportan sobre lo que el modelo ya sabe.
  - Métodos de trabajo (mattpocock/skills, de lo más instalado): interrogar un plan antes de programar, pasar un plan a especificación y tareas, diagnóstico de errores difíciles, traspaso entre hilos. Se solapan con las reglas CVP (desglose, borradores, hand-over, informe final) y traerían una segunda forma de trabajar que competiría con ellas.
- **Riesgo.** Una skill son instrucciones que el hilo obedece con todos sus permisos: el equipo del propietario, la BD de producción, las credenciales de AWS y el certificado con el que se presenta a la AEAT. Publicar una solo exige una cuenta de GitHub. El estudio ToxicSkills de Snyk (febrero de 2026, casi 4.000 skills de ClawHub y skills.sh) encontró algún fallo de seguridad en el 37 %, fallos críticos en el 13 % y 76 skills maliciosas confirmadas. skills.sh muestra ya auditorías automáticas por skill, pero una skill puede cambiar después de instalada si se actualiza sola. Por eso: solo fuentes de confianza, leídas antes, y copiadas al repositorio en una versión fija en vez de instaladas desde fuera.
- **Sobrecarga.** Cada skill añade una línea a lo que todo hilo lee al empezar, y si dos se parecen el hilo puede elegir mal. Pocas, con descripción precisa, y cada una sustituyendo texto que hoy va en la memoria o en las reglas, no sumándose a él.
- **Skills propias: candidatas.** Procedimientos que hoy cada hilo reconstruye a partir de la memoria, y donde se han visto fallos repetidos:
  - Preparar el entorno de un hilo: clon o worktree propio, copia de la BD de pruebas más al día, cerrar ProContaVF.exe antes de compilar, compilar, arrancar con `--bd`, y borrar la carpeta al terminar.
  - Probar en pantalla: uso del ordenador con la tarjeta de permiso (enlace local, todas las aplicaciones de una vez, caducidad a los cinco minutos), capturas y qué no usar (navegador integrado con ficheros locales).
  - Instalar en producción: `instalar.cmd`, respaldo de la versión anterior, el Conector solo con Claude Desktop cerrado, y anotar qué queda instalado.
  - Cambio de esquema: número de esquema siguiente, migración, regla «Campos de subcuenta», pruebas de Access y aviso de que afecta a producción.
  - Cierre de un hilo: informe final, validación del borrador, fusión, actualización del clon local y limpieza.
- **Qué no debe ser una skill.** Las reglas que aplican a todo hilo siempre (reglas CVP y Project rules) siguen en `docs/global-rules.md`. El conocimiento funcional y fiscal sigue en los nodos. Una skill es para un procedimiento de varios pasos que solo hace falta a veces.
- **Coste de hacerlo.** Bajo: cada skill propia es un fichero de texto en el repositorio, sin tocar el programa. El trabajo está en redactarlas bien y en quitar de la memoria lo que pasen a cubrir. Hay que comprobar que los hilos que se abren en el equipo del propietario cargan las skills del repositorio (deberían, al trabajar dentro de un clon), y eso se ve con una sola skill de prueba.
