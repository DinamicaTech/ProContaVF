---
title: API de La Caixa
status: draft
depends_on: [architecture, integraciones, norma43/bancos, norma43/remesas]
threads:
  - 2026-12-22 11:05 · Decidir cómo conectar con la API de La Caixa | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G6SDvGk6QCE1aJsRcinTYGM
---
## Summary
Borrador: conectar ProContaVF con la pasarela API de La Caixa para enviar remesas SEPA, descargar ficheros N43 y otras operaciones, saliendo por la IP fija del servidor de la nube a través de un túnel cifrado (architecture 2026-12-22 11:05). La conexión y su proxy de salida se configuran en Parámetros y tablas › Integraciones › «La Caixa · Conexión».
Pendiente: la respuesta del banco (IPs admitidas, certificado de cliente, entorno de pruebas) y elegir la técnica del túnel.
**Aceptación:** desde «La Caixa · Conexión», «Probar la conexión» llega a la API del banco por el servidor de la nube (el banco ve su IP) con la IP doméstica variable; con el túnel caído, ProContaVF dice qué pasa y que se pueden seguir importando los N43 a mano; ninguna clave ni certificado está en el repositorio ni en el servidor.

## Decisions
- 2026-12-22 11:05 · Creado como borrador desde el hilo «Decidir cómo conectar con la API de La Caixa», con el OK del propietario (11:00).
- 2026-12-22 11:05 · En el servidor de la nube hay que activar o instalar algo en cualquier caso: un túnel necesita dos extremos. Opciones: (A) OpenSSH Server, que es una característica de serie de Windows Server (se activa, no se instala nada de fuera); el equipo del propietario abre el túnel y ProContaVF usa un proxy SOCKS5 local, que .NET admite sin dependencias nuevas, y el servidor solo deja salir hacia el dominio de la API. (B) WireGuard en los dos equipos y NAT en el servidor (New-NetNat de Windows), sin proxy en ProContaVF, enrutando solo las IPs del banco por el túnel; es más configuración y depende de que esas IPs no cambien. Recomendada A.

## Requirements
- 2026-12-22 10:54 · El Banco 'La Caixa' me ofrece una pasarela API por la que podremos enviar remesas SEPA, descargar ficheros N43 y algunas operaciones más. Lo único es que para empezar, me han pedido una IP fija.
- 2026-12-22 11:05 · draft: Conectar con la API de La Caixa (envío de remesas SEPA, descarga de N43 y otras operaciones) saliendo por la IP fija del servidor de la nube a través de un túnel cifrado, con la conexión y su proxy de salida en Parámetros y tablas › Integraciones › «La Caixa · Conexión».
- 2026-12-22 11:05 · question: ¿Qué túnel se monta hacia el servidor de la nube? A) OpenSSH de serie en Windows Server + proxy SOCKS5 en ProContaVF (nada de fuera, recomendada); B) WireGuard en los dos equipos + NAT en el servidor (sin proxy en ProContaVF, más configuración).
- 2026-12-22 11:05 · question: Respuesta de La Caixa: ¿admiten más de una IP (respaldo)?, ¿piden certificado de cliente?, ¿el entorno de pruebas usa la misma lista de IPs?
