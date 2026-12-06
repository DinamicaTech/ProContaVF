---
name: cambio-de-esquema
description: Pasos para cambiar la estructura de la BD de ProContaVF (tabla, columna, índice o relación nuevos o modificados) con una migración. Úsala en cuanto un cambio necesite tocar el esquema de Access, antes de escribir la migración, y al mezclar main si otro hilo ha añadido migraciones.
---

# Cambio de esquema

El esquema tiene un solo dueño, el nodo `docs/datos/esquema.md`, y solo cambia con migraciones en `src/ProConta.Datos.Esquema/Migraciones`. Nunca se toca una BD a mano ni con DDL suelto desde otra área.

## Antes de escribir nada

1. **Dilo en el desglose.** Un cambio de esquema es siempre caso (b): espera la validación del propietario. Indica tablas y columnas, si solo añade o también cambia o borra, y que al instalarlo producción pedirá actualizar la BD. Cambiar el formato de datos existentes o borrar columnas pide su OK expreso (regla «Ask before destroying»).
2. **Mira los límites de Access.** Sociedades, Facturas y SociedadesEjercicios ya están en el máximo de 32 índices y relaciones: no admiten más. Una tabla nueva que cuelgue de ellas va sin relación, como ya hacen otras.
3. **Reserva el hueco.** Otros hilos pueden estar añadiendo migraciones a la vez. Mira `docs/.open-work.md` y las PR abiertas para saber si hay otra en marcha.

## La migración

1. Escríbela en el fichero `Migraciones<Área>.cs` de su área, declarativa e idempotente (pasos que comprueban si ya están hechos), como las que ya hay.
2. Identificador `yyyyMMdd_HHmm_NOMBRE` con la fecha y hora de diseño, un orden `yyMMddNNN` posterior al de la última migración, y el nodo que la pide.
3. Añádela **al final** de `CatalogoMigraciones.Todas`. La versión del esquema es 1 más el número de migraciones del catálogo, así que el número que le toca es el siguiente al de `main` en ese momento.
4. **Descripciones.** Toda tabla y todo campo nuevos llevan su descripción en la propia migración (`Descripciones`), en lenguaje del propietario. La prueba `DescripcionesCamposTests` falla si falta alguna.
5. **Subcuentas.** Si una columna nueva guarda una subcuenta, lleva «Cuenta» en el nombre y entra en la lista de propagación del plan de cuentas o en la de excluidas con su motivo (regla «Campos de subcuenta»). La prueba `PropagacionSubcuentasTests` lo vigila.
6. **Importes** en `CURRENCY` en la BD y `decimal` en el código (regla «Money»).
7. Si la migración necesita datos que pueden no estar, declara una comprobación previa: se ejecuta antes de la copia y de cambiar nada.

## Probar

1. Con la skill `entorno-hilo`, haz una copia nueva de la BD de pruebas y ábrela con tu versión: el programa ofrecerá «Actualizar ahora». Comprueba que actualiza, y que al abrirla por segunda vez ya no pide nada.
2. Pasa las pruebas del área Datos y las de tu área: `probar.cmd area Datos,<Área>` o `probar.cmd cambios`. El esquema es código compartido, así que la batería completa queda pendiente y se dice en el informe final.
3. No uses nunca la BD de producción para probar una migración. Si hace falta comprobarla con datos reales, se hace sobre una copia y con permiso del propietario.

## Si main avanza mientras trabajas

Al mezclar `main`, si otro hilo ha añadido migraciones, las suyas van antes y la tuya sigue al final: su número de versión sube. Entonces:

1. Corrige el número de versión allí donde lo hayas escrito (decisiones del nodo, descripción de la PR, memoria).
2. Las copias de BD que ya habías actualizado con tu migración en el orden antiguo no valen: bórralas y haz una nueva.
3. Vuelve a compilar y a pasar las pruebas del área Datos.

## Documentar

- En `docs/datos/esquema.md`: una decisión «Versión N: migración `<identificador>` (orden …, de <nodo> <fecha>)» con lo que crea o cambia, y la línea «Derived from <nodo>» en sus Requirements.
- En el nodo que pide el cambio: la decisión con el número de esquema.
- El diccionario de datos (`diccionario/`) se genera con `ActualizadorEsquema diccionario` y no se edita a mano. Regenerarlo lee la maestra y pide permiso del propietario: si no lo regeneras, dilo en el informe.

## En el informe final

Di el número de esquema nuevo, que al instalar la versión el programa pedirá «Actualizar ahora» en producción (con copia previa), y si la migración solo añade o también cambia datos.
