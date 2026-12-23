---
title: NIF del titular en la web de huéspedes
status: draft
depends_on: [facturacion/reservas/impuesto-turistico/enlace-para-el-huesped]
threads:
  - 2026-12-23 12:35 · Valorar la web de huéspedes con PayPal | https://claude.ai/code/project/chan_01SQZ7PCqQx2V9FyGTmZCe5G?thread=cmsg_01SQZ7PCqQx2V9FyGTmZCe5G8bj6T4Kh8Q4bnVjH918Fp6
---
## Summary
Pendiente: que la web de huéspedes pida el documento (NIF, NIE o pasaporte) y el país del titular de la reserva cuando ProContaVF no lo tenga, para poder emitir la factura de la estancia, y que ProContaVF lo recoja en la ficha del tercero.
**Aceptación:** con un enlace de una reserva sin documento del titular, la web lo pide antes de pagar; el dato llega a ProContaVF y queda en la ficha del titular sin pisar uno que ya exista.

## Decisions

## Requirements
- 2026-12-23 10:04 · Ok, de momento sin NIF del titular, aunque probablemente lo necesitemos más adelante ya que no siempre el viajero rellena el parte de viajeros y no tendremos los datos para emitir la factura
- 2026-12-23 12:33 · draft: Que la web de huéspedes pida el documento y el país del titular de la reserva cuando ProContaVF no los tenga, y que ProContaVF los guarde en su ficha para emitir la factura de la estancia.
