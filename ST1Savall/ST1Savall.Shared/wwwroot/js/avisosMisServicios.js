export function leer(clave) {
    try {
        const valor = localStorage.getItem(clave);
        if (valor === null) return null;
        const ids = JSON.parse(valor);
        return Array.isArray(ids) ? ids : null;
    } catch { return null; }
}

export function guardar(clave, ids) {
    localStorage.setItem(clave, JSON.stringify(ids));
}

export function leerAvisos(clave) {
    try { const valor = JSON.parse(localStorage.getItem(clave) || "[]"); return Array.isArray(valor) ? valor : []; } catch { return []; }
}
export function aceptarAviso(clave, id) {
    const vistos = leerAvisos(clave);
    if (!vistos.includes(id)) vistos.push(id);
    localStorage.setItem(clave, JSON.stringify(vistos));
}
