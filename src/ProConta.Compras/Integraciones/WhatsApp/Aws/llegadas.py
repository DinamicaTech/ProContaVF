"""Aviso de llegadas del intermediario de WhatsApp de ProContaVF (integraciones/whatsapp, entrega 6).

Una regla de EventBridge la ejecuta cada 2 minutos, tambien con el programa cerrado. Lee del bucket la lista que publica el programa
(llegadas/reservas.json: reservas con codigo de Nuki cuya estancia esta en curso o empieza pronto, a quien avisar y con que plantilla),
mira en el registro de Nuki si el codigo de cada reserva pendiente ya se ha usado desde el dia de entrada y, la primera vez, manda la
plantilla de WhatsApp a cada destinatario. Solo la primera entrada de cada reserva y a cualquier hora (propietario 2026-12-28 09:22).

Sin dependencias externas: biblioteca estandar de Python 3.12 y boto3, que ya trae Lambda.

En el bucket:
- llegadas/reservas.json          lo escribe el programa (lo lee esta funcion).
- llegadas/avisados/<id>-<movil>.json   un aviso hecho (enviado, o fallido tras tres intentos): con el no se avisa dos veces.
- llegadas/intentos/<id>-<movil>.json   los intentos fallidos de un aviso que aun se reintenta en la siguiente ejecucion.
- llegadas/avisos/<id>-<movil>.json     lo enviado, para que el programa lo apunte en el historial y en la reserva (y lo borre).

Variables de entorno (desde parametros NoEcho de la pila): ALMACEN, TOKEN_ACCESO (Meta), TOKEN_NUKI, ID_NUMERO, VERSION_GRAPH.
"""

import datetime
import json
import os
import re
import urllib.error
import urllib.parse
import urllib.request

RESERVAS = "llegadas/reservas.json"
AVISADOS = "llegadas/avisados/"
AVISOS = "llegadas/avisos/"
INTENTADOS = "llegadas/intentos/"
API_NUKI = "https://api.nuki.io"
MAXIMO_REGISTRO = 50
PAGINAS_REGISTRO = 4
INTENTOS = 3

_s3 = None


def _cliente_s3():
    global _s3
    if _s3 is None:
        import boto3  # Solo en Lambda: las pruebas locales sustituyen el almacen.

        _s3 = boto3.client("s3")
    return _s3


# ------------------------------------------------------------------ fechas


def _ultimo_domingo(anio, mes):
    dia = datetime.date(anio, mes + 1, 1) - datetime.timedelta(days=1) if mes < 12 else datetime.date(anio, 12, 31)
    return dia - datetime.timedelta(days=(dia.weekday() + 1) % 7)


def a_madrid(utc):
    """Hora de Madrid de una hora UTC, con el horario de verano europeo (del ultimo domingo de marzo al de octubre, a la 01:00 UTC)."""
    utc = utc.astimezone(datetime.timezone.utc).replace(tzinfo=None)
    inicio = datetime.datetime.combine(_ultimo_domingo(utc.year, 3), datetime.time(1))
    fin = datetime.datetime.combine(_ultimo_domingo(utc.year, 10), datetime.time(1))
    return utc + datetime.timedelta(hours=2 if inicio <= utc < fin else 1)


def leer_fecha(texto):
    """Fecha ISO de Nuki o del programa ('2026-12-28T14:05:00.000Z') en UTC; None si no se entiende."""
    if not texto:
        return None
    try:
        valor = datetime.datetime.fromisoformat(str(texto).replace("Z", "+00:00"))
    except ValueError:
        return None
    return valor.replace(tzinfo=datetime.timezone.utc) if valor.tzinfo is None else valor.astimezone(datetime.timezone.utc)


def fecha_api(utc):
    return utc.astimezone(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.") + f"{utc.microsecond // 1000:03d}Z"


# ------------------------------------------------------------------ reglas


def pendientes(config, hechos, ahora):
    """Reservas cuya estancia esta en curso (desde el dia de entrada hasta el final del de salida) con algun destinatario aun sin avisar."""
    salida = []
    for r in config.get("reservas") or []:
        desde, hasta = leer_fecha(r.get("desdeUtc")), leer_fecha(r.get("hastaUtc"))
        if not desde or not hasta or not r.get("cerradura") or not r.get("autorizacion") or not (desde <= ahora <= hasta):
            continue
        faltan = [d for d in config.get("destinatarios") or [] if clave_avisado(r, d) not in hechos]
        if faltan:
            salida.append((r, faltan))
    return salida


def es_uso(entrada):
    """Abrir, cerrar o pestillo (acciones 1 a 5) que ha salido bien, como ServicioCerradurasNuki.EsUso del programa."""
    try:
        accion, estado = int(entrada.get("action") or 0), int(entrada.get("state") or 0)
    except (TypeError, ValueError):
        return False
    return 1 <= accion <= 5 and estado not in (9, 10, 224)


def primer_uso(registro, reserva):
    """La entrada mas antigua del registro de esa autorizacion desde el dia de entrada, o None si aun no la ha usado."""
    desde = leer_fecha(reserva.get("desdeUtc"))
    ids = {str(reserva.get("autorizacion"))}
    if reserva.get("autorizacionCerradura"):
        ids.add(str(reserva["autorizacionCerradura"]))
    usos = []
    for e in registro:
        fecha = leer_fecha(e.get("date"))
        if fecha and desde and fecha >= desde and es_uso(e) and str(e.get("authId") or "") in ids:
            usos.append((fecha, e))
    return min(usos, key=lambda x: x[0]) if usos else None


def texto_parametro(valor):
    """Meta no admite saltos de linea, tabuladores ni mas de cuatro espacios seguidos en un hueco, ni que este vacio."""
    texto = re.sub(r"\s+", " ", str(valor or "")).strip()
    return texto or "-"


def parametros(reserva, destinatario, hora):
    """Los siete huecos de aviso_llegada: destinatario, huesped, piso, hora, referencia y plataforma, entrada y salida."""
    return [
        texto_parametro(destinatario.get("nombre")),
        texto_parametro(reserva.get("huesped")),
        texto_parametro(reserva.get("piso")),
        texto_parametro(hora),
        texto_parametro(reserva.get("referencia")),
        texto_parametro(reserva.get("entrada")),
        texto_parametro(reserva.get("salida")),
    ]


def nombre_seguro(texto):
    return re.sub(r"[^A-Za-z0-9._-]", "_", str(texto or ""))[:120] or "sin-id"


def clave_avisado(reserva, destinatario):
    return f"{AVISADOS}{nombre_seguro(reserva.get('id'))}-{nombre_seguro(destinatario.get('movil'))}.json"


def clave_intento(reserva, destinatario):
    return f"{INTENTADOS}{nombre_seguro(reserva.get('id'))}-{nombre_seguro(destinatario.get('movil'))}.json"


def clave_aviso(reserva, destinatario):
    return f"{AVISOS}{nombre_seguro(reserva.get('id'))}-{nombre_seguro(destinatario.get('movil'))}.json"


# ------------------------------------------------------------------ llamadas


def pedir(metodo, url, token, cuerpo=None, tiempo=20):
    datos = json.dumps(cuerpo).encode("utf-8") if cuerpo is not None else None
    cabeceras = {"Authorization": f"Bearer {token}", "Accept": "application/json"}
    if datos is not None:
        cabeceras["Content-Type"] = "application/json"
    peticion = urllib.request.Request(url, data=datos, headers=cabeceras, method=metodo)
    try:
        with urllib.request.urlopen(peticion, timeout=tiempo) as r:
            return r.status, r.read().decode("utf-8")
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode("utf-8", "replace")


def registro_nuki(token, cerradura, autorizacion, desde, llamar=pedir):
    """GET /smartlock/{id}/log de esa autorizacion desde el dia de entrada; si viene lleno, las paginas anteriores (como mucho cuatro)."""
    todas, hasta = [], None
    for _ in range(PAGINAS_REGISTRO):
        consulta = {"limit": str(MAXIMO_REGISTRO), "fromDate": fecha_api(desde), "authId": str(autorizacion)}
        if hasta:
            consulta["toDate"] = fecha_api(hasta)
        estado, texto = llamar("GET", f"{API_NUKI}/smartlock/{urllib.parse.quote(str(cerradura))}/log?{urllib.parse.urlencode(consulta)}", token)
        if estado != 200:
            raise RuntimeError(f"Nuki ha contestado {estado} al leer el registro de la cerradura {cerradura}: {texto[:300]}")
        pagina = json.loads(texto or "[]")
        if not isinstance(pagina, list):
            break
        todas.extend(e for e in pagina if isinstance(e, dict))
        if len(pagina) < MAXIMO_REGISTRO:
            break
        fechas = [f for f in (leer_fecha(e.get("date")) for e in pagina if isinstance(e, dict)) if f]
        if not fechas:
            break
        hasta = min(fechas) - datetime.timedelta(milliseconds=1)
    return todas


def enviar_plantilla(token, id_numero, version, movil, plantilla, valores, llamar=pedir):
    """Manda la plantilla por la Graph API. Devuelve (wamid, None) o (None, error)."""
    cuerpo = {
        "messaging_product": "whatsapp",
        "to": movil,
        "type": "template",
        "template": {
            "name": plantilla["nombre"],
            "language": {"code": plantilla["idioma"]},
            "components": [{"type": "body", "parameters": [{"type": "text", "text": v} for v in valores]}],
        },
    }
    estado, texto = llamar("POST", f"https://graph.facebook.com/{version}/{id_numero}/messages", token, cuerpo)
    try:
        datos = json.loads(texto or "{}")
    except ValueError:
        datos = {}
    if estado == 200 and (datos.get("messages") or [{}])[0].get("id"):
        return datos["messages"][0]["id"], None
    error = (datos.get("error") or {}).get("message") or texto[:300] or f"Meta ha contestado {estado}"
    return None, f"{error} (HTTP {estado})"


# ------------------------------------------------------------------ almacen


class AlmacenS3:
    def __init__(self, bucket):
        self.bucket = bucket

    def leer(self, clave):
        try:
            r = _cliente_s3().get_object(Bucket=self.bucket, Key=clave)
        except _cliente_s3().exceptions.NoSuchKey:
            return None
        return json.loads(r["Body"].read().decode("utf-8"))

    def listar(self, prefijo):
        claves, siguiente = set(), None
        while True:
            extra = {"ContinuationToken": siguiente} if siguiente else {}
            r = _cliente_s3().list_objects_v2(Bucket=self.bucket, Prefix=prefijo, **extra)
            claves.update(o["Key"] for o in r.get("Contents") or [])
            if not r.get("IsTruncated"):
                return claves
            siguiente = r.get("NextContinuationToken")

    def guardar(self, clave, datos):
        _cliente_s3().put_object(
            Bucket=self.bucket, Key=clave, Body=json.dumps(datos, ensure_ascii=False).encode("utf-8"),
            ContentType="application/json", ServerSideEncryption="AES256",
        )


# ------------------------------------------------------------------ proceso


def procesar(entorno, almacen, ahora=None, llamar=pedir):
    """Toda la logica, con el almacen, las llamadas y la hora inyectables para las pruebas. Devuelve un resumen para el registro."""
    ahora = ahora or datetime.datetime.now(datetime.timezone.utc)
    config = almacen.leer(RESERVAS)
    if not config:
        return {"resumen": "sin lista de reservas"}
    plantilla = config.get("plantilla")
    if not plantilla or not plantilla.get("nombre") or not plantilla.get("idioma"):
        return {"resumen": "sin plantilla aprobada"}
    if not config.get("destinatarios"):
        return {"resumen": "sin destinatarios"}
    token_nuki, token_meta = entorno.get("TOKEN_NUKI"), entorno.get("TOKEN_ACCESO")
    id_numero = config.get("idNumero") or entorno.get("ID_NUMERO")
    if not token_nuki or not token_meta or not id_numero:
        return {"resumen": "faltan el token de Nuki, el de Meta o el numero"}
    version = entorno.get("VERSION_GRAPH") or "v23.0"
    hechos = almacen.listar(AVISADOS)
    lista = pendientes(config, hechos, ahora)
    resumen = {"pendientes": len(lista), "enviados": 0, "fallidos": 0, "errores": []}
    for reserva, faltan in lista:
        try:
            registro = registro_nuki(token_nuki, reserva["cerradura"], reserva["autorizacion"], leer_fecha(reserva["desdeUtc"]), llamar)
        except (RuntimeError, ValueError, OSError) as error:
            resumen["errores"].append(str(error))
            continue
        uso = primer_uso(registro, reserva)
        if not uso:
            continue
        fecha_uso, _ = uso
        hora = a_madrid(fecha_uso).strftime("%H:%M")
        for d in faltan:
            intentos = int((almacen.leer(clave_intento(reserva, d)) or {}).get("intentos") or 0)
            valores = parametros(reserva, d, hora)
            wamid, error = enviar_plantilla(token_meta, id_numero, version, d["movil"], plantilla, valores, llamar)
            intentos += 1
            estado = {"reserva": reserva.get("id"), "movil": d.get("movil"), "intentos": intentos, "fecha": ahora.isoformat(), "error": error}
            if wamid is None and intentos < INTENTOS:
                almacen.guardar(clave_intento(reserva, d), estado)
                resumen["errores"].append(error)
                continue
            almacen.guardar(clave_avisado(reserva, d), dict(estado, estado="enviado" if wamid else "fallido"))
            almacen.guardar(clave_aviso(reserva, d), {
                "reserva": reserva.get("id"), "movil": d.get("movil"), "idTercero": d.get("idTercero"), "nombre": d.get("nombre"),
                "plantilla": plantilla["nombre"], "idioma": plantilla["idioma"], "parametros": valores, "wamid": wamid, "error": error,
                "fecha": ahora.isoformat(), "llegadaUtc": fecha_api(fecha_uso), "hora": hora,
            })
            resumen["enviados" if wamid else "fallidos"] += 1
    return resumen


def lambda_handler(evento, contexto):
    resumen = procesar(os.environ, AlmacenS3(os.environ["ALMACEN"]))
    print(json.dumps(resumen, ensure_ascii=False))
    return resumen
