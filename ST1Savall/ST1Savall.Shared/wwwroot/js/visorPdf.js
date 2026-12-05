export function crear(contenido) {
    return URL.createObjectURL(new Blob([contenido], { type: "application/pdf" }));
}

export function liberar(url) {
    URL.revokeObjectURL(url);
}
