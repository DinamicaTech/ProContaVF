---
name: probar-en-pantalla
description: Abre ProContaVF en el equipo del propietario y lo maneja con el uso del ordenador (computer use) para probar un cambio en pantalla o hacer capturas, incluida la petición de permiso. Úsala cuando haya que ver el programa funcionando de verdad, comprobar una pantalla o una maqueta, o dar evidencia con capturas; no para pasar pruebas automáticas.
---

# Probar en pantalla

Para ver un cambio funcionando en el programa real, en el equipo del propietario. Antes, el entorno tiene que estar preparado con la skill `entorno-hilo` (carpeta propia, copia de la BD de pruebas y compilación hecha).

## Pedir el permiso

Manejar aplicaciones se hace siempre con el uso del ordenador y su tarjeta de permiso; no busques otra vía.

1. Obtén el enlace local `claude://` de esta sesión (`get_session("self")`).
2. Envía al propietario este texto exacto, con el enlace:
   > Si no te aparece la solicitud de permiso, pulsa Win+R, pega este enlace y pulsa Enter: [ENLACE]
3. Solo después pide el acceso, con **todas** las aplicaciones que vayas a necesitar en una sola petición (ProContaVF, Explorador, Edge, Excel, el visor de PDF…).
4. El aviso no aparece en la vista del proyecto y caduca a los cinco minutos (la petición vuelve como denegada). Si caduca, no lo tomes como un no: reenvía el enlace y repite la petición.
5. El permiso concedido vale para toda la sesión; no lo vuelvas a pedir.

## Abrir el programa

1. Cierra antes tus instancias de pruebas de ProContaVF (ver `entorno-hilo`). Nunca cierres la de producción (`C:\Docs\ProConta`).
2. Arranca con tu copia: `C:\Docs\Codigo\ProContaVF-Hilos\<tema>\ejecutar.cmd --bd "C:\Docs\ProContaVF-validacion\copias-<tema>\ProConta-<tema>-01.accdb"`.
3. Entra con el operador Ronald, sin contraseña. Si la copia pide contraseña, quítasela a ese operador en la copia (nunca en la BD real) y vuelve a entrar.
4. Si el programa avisa de que la base de datos necesita actualizarse, pulsa «Actualizar ahora»: es tu copia.
5. Comprueba en la barra de estado que la versión es la de tu rama y que estás en tu copia, no en producción.

## Qué probar y cómo dejar constancia

- Recorre cada criterio de aceptación del cambio como lo haría el propietario: por el menú, con el teclado y con el ratón, y también el caso que debe dar error.
- Haz una captura de cada pantalla que cambia y de cada resultado que el informe final vaya a dar por comprobado. Guárdalas en `C:\Docs\ProContaVF-validacion\capturas-<tema>` y adjunta al propietario las que le sirvan para decidir.
- El equipo tiene dos monitores de 2560×1440: comprueba que la ventana cabe, que los campos se ajustan a su contenido y que nada queda cortado.
- Lo que no hayas podido comprobar en pantalla se dice en el informe como no comprobado, nunca como hecho.

## Maquetas HTML

No abras ficheros locales (`file://`) con el navegador integrado de Claude: se cuelga. Ábrelos con Edge por el uso del ordenador, o publícalos como artifact.

## Si algo falla

- Tres intentos sin poder manejar la pantalla, o el equipo no responde: para y di qué has intentado y qué necesitas. No lo sustituyas por «las pruebas automáticas pasan».
- Si aparece un error del programa, anota el texto exacto; el detalle queda en `C:\Users\ronald.T-INNOVA\AppData\Local\ProContaVF\errores`.

## Al terminar

Cierra tus instancias del programa y sigue el apartado «Al terminar» de `entorno-hilo`; las capturas se borran con el resto de lo del hilo, salvo las adjuntadas al propietario.
