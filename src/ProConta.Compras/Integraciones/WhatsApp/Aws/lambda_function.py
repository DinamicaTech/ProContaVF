"""Intermediario de WhatsApp de ProContaVF (integraciones/whatsapp, entrega 1).

Recibe el webhook de la API de WhatsApp Business (Meta) en una Function URL de AWS Lambda y deja cada mensaje en el
bucket privado de la sociedad, de donde lo recogera el programa (entrega 2). Sin dependencias externas: solo la
biblioteca estandar de Python 3.12 y boto3, que ya trae el entorno de Lambda.

- GET: verificacion de Meta (hub.mode=subscribe, hub.verify_token, hub.challenge): devuelve el challenge si el token
  coincide con TOKEN_VERIFICACION; si no, 403.
- POST: valida la firma X-Hub-Signature-256 (HMAC-SHA256 del cuerpo con el App secret). Si no cuadra, 401 y no guarda
  nada. Si cuadra, guarda el JSON de cada mensaje en entrantes/<phone_number_id>/<aaaa>/<mm>/<id del mensaje>.json y,
  si trae fichero (document, image, audio, video, sticker), lo descarga enseguida de Meta (lo guarda poco tiempo) al
  mismo prefijo. Los avisos de estado (enviado, entregado, leido) van a estados/. Responde 200.

Variables de entorno (las pone la pila de CloudFormation desde parametros NoEcho):
ALMACEN, TOKEN_VERIFICACION, SECRETO_APP, TOKEN_ACCESO, VERSION_GRAPH.
"""

import base64
import datetime
import hashlib
import hmac
import json
import os
import re
import urllib.request

TIPOS_CON_FICHERO = ("document", "image", "audio", "video", "sticker")
EXTENSIONES = {
    "application/pdf": ".pdf",
    "image/jpeg": ".jpg",
    "image/png": ".png",
    "image/webp": ".webp",
    "audio/ogg": ".ogg",
    "audio/mpeg": ".mp3",
    "audio/mp4": ".m4a",
    "audio/aac": ".aac",
    "video/mp4": ".mp4",
    "video/3gpp": ".3gp",
    "text/plain": ".txt",
    "application/msword": ".doc",
    "application/vnd.openxmlformats-officedocument.wordprocessingml.document": ".docx",
    "application/vnd.ms-excel": ".xls",
    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet": ".xlsx",
}

_s3 = None


def _cliente_s3():
    global _s3
    if _s3 is None:
        import boto3  # Solo en Lambda: las pruebas locales sustituyen guardar() y no necesitan boto3.

        _s3 = boto3.client("s3")
    return _s3


def respuesta(estado, cuerpo="", tipo="text/plain"):
    return {"statusCode": estado, "headers": {"Content-Type": tipo}, "body": cuerpo}


def verificar(parametros, token_esperado):
    """GET de verificacion del webhook de Meta."""
    parametros = parametros or {}
    if (
        parametros.get("hub.mode") == "subscribe"
        and token_esperado
        and hmac.compare_digest(parametros.get("hub.verify_token") or "", token_esperado)
    ):
        return respuesta(200, parametros.get("hub.challenge") or "")
    return respuesta(403, "token de verificacion incorrecto")


def firma_valida(cuerpo, cabecera, secreto):
    """True si X-Hub-Signature-256 ('sha256=<hex>') es el HMAC-SHA256 del cuerpo con el App secret."""
    if not cabecera or not secreto or not cabecera.startswith("sha256="):
        return False
    esperada = hmac.new(secreto.encode("utf-8"), cuerpo, hashlib.sha256).hexdigest()
    return hmac.compare_digest(cabecera[len("sha256="):].strip().lower(), esperada)


def cuerpo_crudo(evento):
    cuerpo = evento.get("body") or ""
    if evento.get("isBase64Encoded"):
        return base64.b64decode(cuerpo)
    return cuerpo.encode("utf-8")


def cabecera(evento, nombre):
    for clave, valor in (evento.get("headers") or {}).items():
        if clave.lower() == nombre:
            return valor
    return None


def nombre_seguro(texto):
    """Solo letras, cifras, punto, guion y guion bajo: lo demas se cambia por '_' (ids de Meta como 'wamid.HBg...=')."""
    return re.sub(r"[^A-Za-z0-9._-]", "_", texto or "")[:200] or "sin-id"


def prefijo(telefono, cuando, carpeta="entrantes"):
    return f"{carpeta}/{nombre_seguro(telefono)}/{cuando:%Y}/{cuando:%m}/"


def fecha_mensaje(mensaje, ahora):
    try:
        return datetime.datetime.fromtimestamp(int(mensaje.get("timestamp")), datetime.timezone.utc)
    except (TypeError, ValueError):
        return ahora


def extension(mime, nombre_fichero):
    if nombre_fichero and "." in nombre_fichero:
        return "." + nombre_seguro(nombre_fichero.rsplit(".", 1)[1])[:10]
    return EXTENSIONES.get((mime or "").split(";")[0].strip().lower(), ".bin")


def repartir(datos, ahora):
    """De la notificacion de Meta saca lo que hay que guardar: [(clave, bytes JSON, media o None)]."""
    salida = []
    for entrada in datos.get("entry") or []:
        for cambio in entrada.get("changes") or []:
            valor = cambio.get("value") or {}
            metadatos = valor.get("metadata") or {}
            telefono = metadatos.get("phone_number_id") or "sin-numero"
            for mensaje in valor.get("messages") or []:
                cuando = fecha_mensaje(mensaje, ahora)
                base = prefijo(telefono, cuando) + nombre_seguro(mensaje.get("id"))
                registro = {
                    "recibido": ahora.isoformat(),
                    "metadata": metadatos,
                    "contacts": valor.get("contacts") or [],
                    "message": mensaje,
                }
                media = None
                tipo = mensaje.get("type")
                if tipo in TIPOS_CON_FICHERO and (mensaje.get(tipo) or {}).get("id"):
                    datos_media = mensaje[tipo]
                    media = {
                        "id": datos_media["id"],
                        "clave": base + extension(datos_media.get("mime_type"), datos_media.get("filename")),
                        "mime": datos_media.get("mime_type") or "application/octet-stream",
                    }
                    registro["fichero"] = media["clave"]
                salida.append((base + ".json", json.dumps(registro, ensure_ascii=False).encode("utf-8"), media))
            for estado in valor.get("statuses") or []:
                cuando = fecha_mensaje(estado, ahora)
                clave = (
                    prefijo(telefono, cuando, "estados")
                    + nombre_seguro(estado.get("id"))
                    + "-"
                    + nombre_seguro(estado.get("status"))
                    + ".json"
                )
                registro = {"recibido": ahora.isoformat(), "metadata": metadatos, "status": estado}
                salida.append((clave, json.dumps(registro, ensure_ascii=False).encode("utf-8"), None))
    return salida


def pedir(url, token, tiempo=20):
    peticion = urllib.request.Request(url, headers={"Authorization": f"Bearer {token}"})
    with urllib.request.urlopen(peticion, timeout=tiempo) as r:
        return r.read(), r.headers.get("Content-Type")


def descargar_media(id_media, token, version, abrir=pedir):
    """Pide a la Graph API la URL del fichero y lo descarga con el mismo token. Devuelve (bytes, mime)."""
    datos, _ = abrir(f"https://graph.facebook.com/{version}/{id_media}", token)
    url = json.loads(datos.decode("utf-8")).get("url")
    if not url:
        raise ValueError(f"Meta no ha dado la URL del fichero {id_media}")
    return abrir(url, token, 50)


def guardar(clave, contenido, tipo):
    _cliente_s3().put_object(
        Bucket=os.environ["ALMACEN"], Key=clave, Body=contenido, ContentType=tipo, ServerSideEncryption="AES256"
    )


def procesar(evento, entorno, guardar_fn=guardar, descargar_fn=descargar_media, ahora=None):
    """Toda la logica, con el entorno y el almacen inyectables para las pruebas."""
    metodo = ((evento.get("requestContext") or {}).get("http") or {}).get("method", "").upper()
    if metodo == "GET":
        return verificar(evento.get("queryStringParameters"), entorno.get("TOKEN_VERIFICACION"))
    if metodo != "POST":
        return respuesta(405, "metodo no admitido")
    cuerpo = cuerpo_crudo(evento)
    if not firma_valida(cuerpo, cabecera(evento, "x-hub-signature-256"), entorno.get("SECRETO_APP")):
        return respuesta(401, "firma incorrecta")
    try:
        datos = json.loads(cuerpo.decode("utf-8"))
    except ValueError:
        return respuesta(400, "cuerpo que no es JSON")
    ahora = ahora or datetime.datetime.now(datetime.timezone.utc)
    for clave, contenido, media in repartir(datos, ahora):
        guardar_fn(clave, contenido, "application/json")
        if media:
            try:
                fichero, mime = descargar_fn(media["id"], entorno.get("TOKEN_ACCESO"), entorno.get("VERSION_GRAPH") or "v23.0")
                guardar_fn(media["clave"], fichero, mime or media["mime"])
            except Exception as error:  # El JSON ya esta guardado: se apunta el fallo para reintentarlo desde el programa.
                print(json.dumps({"aviso": "no se pudo descargar el fichero", "media": media["id"], "error": str(error)}))
                guardar_fn(media["clave"] + ".error.txt", str(error).encode("utf-8"), "text/plain")
    return respuesta(200, "ok")


def lambda_handler(evento, contexto):
    return procesar(evento, os.environ)
