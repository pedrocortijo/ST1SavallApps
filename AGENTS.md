# Notas de implementación

- Las vistas de fotos de solicitudes en los clientes deben cargar el archivo mediante el `HttpClient` autenticado y mostrarlo en el visor integrado. No se debe construir ni abrir una URL absoluta a partir de `Http.BaseAddress`: en algunos clientes esta base es `0.0.0.1` y no es enrutable desde el navegador.
- El endpoint `api/solicitudes/{id}/fotos/{idFoto}` ya proporciona la imagen original; este comportamiento no requiere cambios en la API.
