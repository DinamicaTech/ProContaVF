"""Pruebas del aviso de llegadas del intermediario (integraciones/whatsapp, entrega 6), sin AWS, Nuki ni Meta.

Se ejecutan con:  python -I -B -m unittest discover -s tests/ProConta.Compras.Tests/WhatsApp -p "test_*.py"
(la prueba IntermediarioWhatsAppPythonTests de Compras.Tests las lanza si hay Python en el equipo).
"""

import datetime
import importlib.util
import json
import os
import unittest
import urllib.parse

RUTA = os.path.join(
    os.path.dirname(__file__), "..", "..", "..", "src", "ProConta.Compras", "Integraciones", "WhatsApp", "Aws", "llegadas.py"
)
spec = importlib.util.spec_from_file_location("llegadas", os.path.abspath(RUTA))
ll = importlib.util.module_from_spec(spec)
spec.loader.exec_module(ll)

UTC = datetime.timezone.utc
AHORA = datetime.datetime(2026, 12, 28, 15, 0, tzinfo=UTC)
ENTORNO = {"TOKEN_NUKI": "nuki-prueba", "TOKEN_ACCESO": "meta-prueba", "ID_NUMERO": "111", "VERSION_GRAPH": "v23.0"}


def reserva(id_=576, desde="2026-12-27T23:00:00.000Z", hasta="2027-01-01T22:59:59.999Z", autorizacion="aut-1"):
    return {"id": id_, "huesped": "Eda Muñoz", "piso": "Castelldefels 133 B1", "referencia": "HM5Q8 (Airbnb)", "entrada": "28/12/2026",
            "salida": "01/01/2027", "desdeUtc": desde, "hastaUtc": hasta, "cerradura": "999", "autorizacion": autorizacion}


def config(reservas=None, destinatarios=None, plantilla=True):
    return {
        "version": 1, "idNumero": "111",
        "plantilla": {"nombre": "aviso_llegada", "idioma": "es"} if plantilla else None,
        "destinatarios": destinatarios if destinatarios is not None else [{"idTercero": 7, "nombre": "Marta", "movil": "34630000001"}],
        "reservas": reservas if reservas is not None else [reserva()],
    }


class Almacen:
    def __init__(self, inicial=None):
        self.ficheros = dict(inicial or {})

    def leer(self, clave):
        return self.ficheros.get(clave)

    def listar(self, prefijo):
        return {k for k in self.ficheros if k.startswith(prefijo)}

    def guardar(self, clave, datos):
        self.ficheros[clave] = datos


class Llamadas:
    """Nuki y Meta falsos: el registro de cada autorizacion y lo que contesta Meta."""

    def __init__(self, registro=None, meta=(200, {"messages": [{"id": "wamid.1"}]})):
        self.registro = registro or {}
        self.meta = meta
        self.peticiones = []

    def __call__(self, metodo, url, token, cuerpo=None, tiempo=20):
        self.peticiones.append((metodo, url, token, cuerpo))
        if url.startswith(ll.API_NUKI):
            consulta = urllib.parse.parse_qs(urllib.parse.urlparse(url).query)
            return 200, json.dumps(self.registro.get(consulta["authId"][0], []))
        estado, datos = self.meta
        return estado, json.dumps(datos)

    def envios(self):
        return [p for p in self.peticiones if "graph.facebook.com" in p[1]]


def uso(fecha, auth="aut-1", accion=1, estado=0):
    return {"date": fecha, "authId": auth, "action": accion, "trigger": 255, "state": estado, "name": "HM5Q8"}


class PruebasLlegadas(unittest.TestCase):
    def test_hora_de_madrid_con_horario_de_verano_e_invierno(self):
        self.assertEqual(ll.a_madrid(datetime.datetime(2026, 12, 28, 14, 5, tzinfo=UTC)).strftime("%H:%M"), "15:05")
        self.assertEqual(ll.a_madrid(datetime.datetime(2026, 7, 1, 14, 5, tzinfo=UTC)).strftime("%H:%M"), "16:05")
        # Cambio de hora de 2026: domingo 29 de marzo y domingo 25 de octubre, a la 01:00 UTC.
        self.assertEqual(ll.a_madrid(datetime.datetime(2026, 3, 29, 0, 59, tzinfo=UTC)).strftime("%H:%M"), "01:59")
        self.assertEqual(ll.a_madrid(datetime.datetime(2026, 3, 29, 1, 0, tzinfo=UTC)).strftime("%H:%M"), "03:00")
        self.assertEqual(ll.a_madrid(datetime.datetime(2026, 10, 25, 0, 59, tzinfo=UTC)).strftime("%H:%M"), "02:59")
        self.assertEqual(ll.a_madrid(datetime.datetime(2026, 10, 25, 1, 0, tzinfo=UTC)).strftime("%H:%M"), "02:00")

    def test_avisa_una_vez_de_la_primera_entrada_con_la_plantilla(self):
        almacen = Almacen({ll.RESERVAS: config()})
        llamadas = Llamadas({"aut-1": [uso("2026-12-28T16:30:00.000Z"), uso("2026-12-28T14:05:00.000Z"), uso("2026-12-27T10:00:00.000Z")]})
        r = ll.procesar(ENTORNO, almacen, AHORA, llamadas)
        self.assertEqual((r["enviados"], r["fallidos"]), (1, 0))
        envio = llamadas.envios()[0]
        self.assertEqual(envio[2], "meta-prueba")
        self.assertIn("/v23.0/111/messages", envio[1])
        plantilla = envio[3]["template"]
        self.assertEqual((plantilla["name"], plantilla["language"]["code"]), ("aviso_llegada", "es"))
        # La primera entrada desde el dia de entrada (la del 27 es de antes de entrar) en hora de Madrid.
        self.assertEqual([p["text"] for p in plantilla["components"][0]["parameters"]],
                         ["Marta", "Eda Muñoz", "Castelldefels 133 B1", "15:05", "HM5Q8 (Airbnb)", "28/12/2026", "01/01/2027"])
        aviso = almacen.ficheros["llegadas/avisos/576-34630000001.json"]
        self.assertEqual((aviso["wamid"], aviso["hora"], aviso["idTercero"], aviso["llegadaUtc"]), ("wamid.1", "15:05", 7, "2026-12-28T14:05:00.000Z"))
        self.assertEqual(almacen.ficheros["llegadas/avisados/576-34630000001.json"]["estado"], "enviado")
        # Nuki se consulta con el codigo y desde el dia de entrada.
        nuki = [p for p in llamadas.peticiones if p[1].startswith(ll.API_NUKI)][0]
        self.assertIn("/smartlock/999/log?", nuki[1])
        self.assertIn("authId=aut-1", nuki[1])
        self.assertIn("fromDate=2026-12-27T23%3A00%3A00.000Z", nuki[1])
        self.assertEqual(nuki[2], "nuki-prueba")
        # La siguiente ejecucion ya no avisa ni pregunta a Nuki: solo la primera entrada.
        llamadas.peticiones.clear()
        r = ll.procesar(ENTORNO, almacen, AHORA + datetime.timedelta(minutes=2), llamadas)
        self.assertEqual((r["pendientes"], llamadas.peticiones), (0, []))

    def test_sin_uso_del_codigo_o_con_uso_fallido_no_avisa(self):
        almacen = Almacen({ll.RESERVAS: config()})
        llamadas = Llamadas({"aut-1": [uso("2026-12-28T14:05:00.000Z", estado=10), uso("2026-12-28T14:06:00.000Z", accion=0),
                                       uso("2026-12-28T14:07:00.000Z", auth="otro")]})
        r = ll.procesar(ENTORNO, almacen, AHORA, llamadas)
        self.assertEqual((r["pendientes"], r["enviados"]), (1, 0))
        self.assertEqual(llamadas.envios(), [])
        self.assertFalse(any(k.startswith(ll.AVISADOS) for k in almacen.ficheros))

    def test_fuera_de_la_estancia_no_se_mira(self):
        almacen = Almacen({ll.RESERVAS: config([reserva(desde="2026-12-29T23:00:00.000Z", hasta="2027-01-02T22:59:59.999Z"),
                                                 reserva(id_=1, desde="2026-12-20T23:00:00.000Z", hasta="2026-12-25T22:59:59.999Z")])})
        llamadas = Llamadas()
        self.assertEqual(ll.procesar(ENTORNO, almacen, AHORA, llamadas)["pendientes"], 0)
        self.assertEqual(llamadas.peticiones, [])

    def test_varios_destinatarios_y_reintento_si_meta_falla(self):
        destinatarios = [{"idTercero": 7, "nombre": "Marta", "movil": "34630000001"}, {"idTercero": 8, "nombre": "Ronald", "movil": "34630000002"}]
        almacen = Almacen({ll.RESERVAS: config(destinatarios=destinatarios)})
        llamadas = Llamadas({"aut-1": [uso("2026-12-28T14:05:00.000Z")]}, meta=(400, {"error": {"message": "Template name does not exist"}}))
        for i in range(ll.INTENTOS - 1):
            r = ll.procesar(ENTORNO, almacen, AHORA + datetime.timedelta(minutes=2 * i), llamadas)
            self.assertEqual((r["enviados"], r["fallidos"]), (0, 0))
        self.assertEqual(almacen.ficheros["llegadas/intentos/576-34630000001.json"]["intentos"], ll.INTENTOS - 1)
        self.assertFalse(any(k.startswith(ll.AVISOS) for k in almacen.ficheros))
        r = ll.procesar(ENTORNO, almacen, AHORA + datetime.timedelta(minutes=10), llamadas)
        self.assertEqual(r["fallidos"], 2)
        aviso = almacen.ficheros["llegadas/avisos/576-34630000002.json"]
        self.assertIsNone(aviso["wamid"])
        self.assertIn("Template name does not exist", aviso["error"])
        self.assertEqual(almacen.ficheros["llegadas/avisados/576-34630000002.json"]["estado"], "fallido")
        n = len(llamadas.envios())
        ll.procesar(ENTORNO, almacen, AHORA + datetime.timedelta(minutes=12), llamadas)
        self.assertEqual(len(llamadas.envios()), n)

    def test_sin_plantilla_sin_destinatarios_o_sin_lista_no_hace_nada(self):
        llamadas = Llamadas()
        self.assertEqual(ll.procesar(ENTORNO, Almacen(), AHORA, llamadas)["resumen"], "sin lista de reservas")
        self.assertEqual(ll.procesar(ENTORNO, Almacen({ll.RESERVAS: config(plantilla=False)}), AHORA, llamadas)["resumen"], "sin plantilla aprobada")
        self.assertEqual(ll.procesar(ENTORNO, Almacen({ll.RESERVAS: config(destinatarios=[])}), AHORA, llamadas)["resumen"], "sin destinatarios")
        self.assertEqual(llamadas.peticiones, [])

    def test_un_error_de_nuki_no_para_las_demas_reservas(self):
        almacen = Almacen({ll.RESERVAS: config([reserva(id_=1, autorizacion="mala"), reserva(id_=2, autorizacion="aut-1")])})

        class ConFallo(Llamadas):
            def __call__(self, metodo, url, token, cuerpo=None, tiempo=20):
                if "authId=mala" in url:
                    return 401, "Unauthorized"
                return super().__call__(metodo, url, token, cuerpo, tiempo)

        llamadas = ConFallo({"aut-1": [uso("2026-12-28T14:05:00.000Z")]})
        r = ll.procesar(ENTORNO, almacen, AHORA, llamadas)
        self.assertEqual(r["enviados"], 1)
        self.assertIn("401", r["errores"][0])

    def test_pagina_el_registro_si_viene_lleno(self):
        llenas = [uso(f"2026-12-28T14:{m:02d}:00.000Z") for m in range(59, 9, -1)]  # 50 entradas, la mas antigua 14:10

        class Paginado(Llamadas):
            def __call__(self, metodo, url, token, cuerpo=None, tiempo=20):
                self.peticiones.append((metodo, url, token, cuerpo))
                if "toDate" in url:
                    return 200, json.dumps([uso("2026-12-28T13:02:00.000Z")])
                return 200, json.dumps(llenas)

        registro = ll.registro_nuki("t", "999", "aut-1", datetime.datetime(2026, 12, 27, 23, tzinfo=UTC), Paginado())
        self.assertEqual(len(registro), 51)
        self.assertEqual(ll.primer_uso(registro, reserva())[0], datetime.datetime(2026, 12, 28, 13, 2, tzinfo=UTC))

    def test_los_huecos_no_llevan_saltos_ni_quedan_vacios(self):
        self.assertEqual(ll.texto_parametro("  Eda\n\tMuñoz     De  Alban "), "Eda Muñoz De Alban")
        self.assertEqual(ll.texto_parametro(""), "-")
        self.assertEqual(ll.clave_avisado({"id": 5}, {"movil": "34 630/1"}), "llegadas/avisados/5-34_630_1.json")


if __name__ == "__main__":
    unittest.main()
