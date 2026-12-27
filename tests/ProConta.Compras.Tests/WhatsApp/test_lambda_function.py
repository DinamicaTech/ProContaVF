"""Pruebas del intermediario de WhatsApp (integraciones/whatsapp, entrega 1), sin AWS ni Meta.

Se ejecutan con:  python -I -B -m unittest discover -s tests/ProConta.Compras.Tests/WhatsApp -p "test_*.py"
(la prueba IntermediarioWhatsAppPythonTests de Compras.Tests las lanza si hay Python en el equipo).
"""

import base64
import datetime
import hashlib
import hmac
import importlib.util
import json
import os
import unittest

RUTA = os.path.join(
    os.path.dirname(__file__), "..", "..", "..", "src", "ProConta.Compras", "Integraciones", "WhatsApp", "Aws", "lambda_function.py"
)
spec = importlib.util.spec_from_file_location("lambda_function", os.path.abspath(RUTA))
lf = importlib.util.module_from_spec(spec)
spec.loader.exec_module(lf)

SECRETO = "secreto-de-la-app-de-prueba"
ENTORNO = {"TOKEN_VERIFICACION": "verifica-123", "SECRETO_APP": SECRETO, "TOKEN_ACCESO": "token-prueba", "VERSION_GRAPH": "v23.0"}
AHORA = datetime.datetime(2026, 12, 26, 20, 0, tzinfo=datetime.timezone.utc)


def firmar(cuerpo):
    return "sha256=" + hmac.new(SECRETO.encode(), cuerpo, hashlib.sha256).hexdigest()


def post(cuerpo, firma=None, base64_=False):
    return {
        "requestContext": {"http": {"method": "POST"}},
        "headers": {"x-hub-signature-256": firma if firma is not None else firmar(cuerpo)},
        "body": base64.b64encode(cuerpo).decode() if base64_ else cuerpo.decode(),
        "isBase64Encoded": base64_,
    }


def notificacion(mensajes=None, estados=None):
    valor = {"messaging_product": "whatsapp", "metadata": {"display_phone_number": "34600000000", "phone_number_id": "1234567890"},
             "contacts": [{"profile": {"name": "Prueba"}, "wa_id": "34600000001"}]}
    if mensajes is not None:
        valor["messages"] = mensajes
    if estados is not None:
        valor["statuses"] = estados
    return json.dumps({"object": "whatsapp_business_account", "entry": [{"id": "999", "changes": [{"field": "messages", "value": valor}]}]}).encode()


class Verificacion(unittest.TestCase):
    def get(self, parametros):
        return lf.procesar({"requestContext": {"http": {"method": "GET"}}, "queryStringParameters": parametros}, ENTORNO)

    def test_devuelve_el_challenge_si_el_token_coincide(self):
        r = self.get({"hub.mode": "subscribe", "hub.verify_token": "verifica-123", "hub.challenge": "4711"})
        self.assertEqual((r["statusCode"], r["body"]), (200, "4711"))

    def test_rechaza_otro_token_o_modo(self):
        self.assertEqual(self.get({"hub.mode": "subscribe", "hub.verify_token": "otro", "hub.challenge": "1"})["statusCode"], 403)
        self.assertEqual(self.get({"hub.mode": "unsubscribe", "hub.verify_token": "verifica-123", "hub.challenge": "1"})["statusCode"], 403)
        self.assertEqual(self.get(None)["statusCode"], 403)

    def test_sin_token_configurado_nunca_verifica(self):
        r = lf.verificar({"hub.mode": "subscribe", "hub.verify_token": "", "hub.challenge": "1"}, "")
        self.assertEqual(r["statusCode"], 403)


class Firma(unittest.TestCase):
    def test_firma_correcta_e_incorrecta(self):
        cuerpo = b'{"a":1}'
        self.assertTrue(lf.firma_valida(cuerpo, firmar(cuerpo), SECRETO))
        self.assertFalse(lf.firma_valida(cuerpo + b" ", firmar(cuerpo), SECRETO))
        self.assertFalse(lf.firma_valida(cuerpo, firmar(cuerpo), "otro"))
        self.assertFalse(lf.firma_valida(cuerpo, None, SECRETO))
        self.assertFalse(lf.firma_valida(cuerpo, firmar(cuerpo)[7:], SECRETO))

    def test_post_con_firma_mala_da_401_y_no_guarda_nada(self):
        guardados = []
        cuerpo = notificacion([{"id": "wamid.X", "type": "text", "timestamp": "1798311600", "text": {"body": "hola"}}])
        r = lf.procesar(post(cuerpo, firma="sha256=00"), ENTORNO, guardar_fn=lambda *a: guardados.append(a))
        self.assertEqual(r["statusCode"], 401)
        self.assertEqual(guardados, [])

    def test_otro_metodo_da_405(self):
        self.assertEqual(lf.procesar({"requestContext": {"http": {"method": "PUT"}}}, ENTORNO)["statusCode"], 405)


class Guardado(unittest.TestCase):
    def test_texto_se_guarda_por_numero_anio_mes_e_id(self):
        guardados = {}
        cuerpo = notificacion([{"id": "wamid.HBg=/x", "type": "text", "timestamp": "1798311600", "text": {"body": "hola"}}])
        r = lf.procesar(post(cuerpo, base64_=True), ENTORNO, guardar_fn=lambda c, b, t: guardados.__setitem__(c, (b, t)), ahora=AHORA)
        self.assertEqual(r["statusCode"], 200)
        self.assertEqual(list(guardados), ["entrantes/1234567890/2026/12/wamid.HBg__x.json"])
        registro = json.loads(guardados["entrantes/1234567890/2026/12/wamid.HBg__x.json"][0])
        self.assertEqual(registro["message"]["text"]["body"], "hola")
        self.assertEqual(registro["metadata"]["phone_number_id"], "1234567890")

    def test_documento_descarga_el_fichero_al_mismo_prefijo(self):
        guardados = {}
        pedidos = []

        def descargar(id_media, token, version):
            pedidos.append((id_media, token, version))
            return b"%PDF-1.7", "application/pdf"

        cuerpo = notificacion([{"id": "wamid.D1", "type": "document", "timestamp": "1798311600",
                                "document": {"id": "MEDIA1", "mime_type": "application/pdf", "filename": "factura.pdf"}}])
        lf.procesar(post(cuerpo), ENTORNO, guardar_fn=lambda c, b, t: guardados.__setitem__(c, (b, t)), descargar_fn=descargar, ahora=AHORA)
        self.assertEqual(pedidos, [("MEDIA1", "token-prueba", "v23.0")])
        self.assertEqual(guardados["entrantes/1234567890/2026/12/wamid.D1.pdf"], (b"%PDF-1.7", "application/pdf"))
        self.assertEqual(json.loads(guardados["entrantes/1234567890/2026/12/wamid.D1.json"][0])["fichero"], "entrantes/1234567890/2026/12/wamid.D1.pdf")

    def test_imagen_sin_nombre_toma_la_extension_del_tipo(self):
        guardados = {}
        cuerpo = notificacion([{"id": "wamid.I1", "type": "image", "timestamp": "1798311600", "image": {"id": "M2", "mime_type": "image/jpeg"}}])
        lf.procesar(post(cuerpo), ENTORNO, guardar_fn=lambda c, b, t: guardados.__setitem__(c, (b, t)),
                    descargar_fn=lambda *a: (b"jpg", "image/jpeg"), ahora=AHORA)
        self.assertIn("entrantes/1234567890/2026/12/wamid.I1.jpg", guardados)

    def test_si_falla_la_descarga_queda_el_json_y_una_nota(self):
        guardados = {}

        def falla(*a):
            raise OSError("caducado")

        cuerpo = notificacion([{"id": "wamid.A1", "type": "audio", "timestamp": "1798311600", "audio": {"id": "M3", "mime_type": "audio/ogg"}}])
        r = lf.procesar(post(cuerpo), ENTORNO, guardar_fn=lambda c, b, t: guardados.__setitem__(c, (b, t)), descargar_fn=falla, ahora=AHORA)
        self.assertEqual(r["statusCode"], 200)
        self.assertIn("entrantes/1234567890/2026/12/wamid.A1.json", guardados)
        self.assertIn("entrantes/1234567890/2026/12/wamid.A1.ogg.error.txt", guardados)

    def test_estados_van_a_su_carpeta(self):
        guardados = {}
        cuerpo = notificacion(estados=[{"id": "wamid.S1", "status": "delivered", "timestamp": "1798311600"}])
        lf.procesar(post(cuerpo), ENTORNO, guardar_fn=lambda c, b, t: guardados.__setitem__(c, (b, t)), ahora=AHORA)
        self.assertEqual(list(guardados), ["estados/1234567890/2026/12/wamid.S1-delivered.json"])

    def test_descargar_media_pide_la_url_y_luego_el_fichero(self):
        llamadas = []

        def abrir(url, token, tiempo=20):
            llamadas.append((url, token))
            if url.startswith("https://graph.facebook.com/"):
                return json.dumps({"url": "https://lookaside.example/fichero"}).encode(), "application/json"
            return b"datos", "application/pdf"

        self.assertEqual(lf.descargar_media("M9", "tk", "v23.0", abrir), (b"datos", "application/pdf"))
        self.assertEqual(llamadas, [("https://graph.facebook.com/v23.0/M9", "tk"), ("https://lookaside.example/fichero", "tk")])


if __name__ == "__main__":
    unittest.main()
