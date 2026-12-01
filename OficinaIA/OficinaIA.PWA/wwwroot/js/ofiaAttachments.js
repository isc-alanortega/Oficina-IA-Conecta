// Captura multimodal de imágenes estilo chat Antigravity (Ctrl+V, Drag & Drop y Selector de archivos)
// Comprime automáticamente en Canvas a WebP/JPEG máx 1500px sin perder legibilidad en texto ni código.
window.ofiaAttachments = (() => {
    const MAX_DIM = 1500;
    const MAX_BYTES = 420 * 1024;
    const boundZones = new WeakMap();

    function supportsWebpEncode() {
        try {
            const c = document.createElement('canvas');
            c.width = 2; c.height = 2;
            return c.toDataURL('image/webp').startsWith('data:image/webp');
        } catch {
            return false;
        }
    }

    const USE_WEBP = supportsWebpEncode();

    function loadImageFromFile(file) {
        return new Promise((resolve, reject) => {
            const url = URL.createObjectURL(file);
            const img = new Image();
            img.onload = () => {
                URL.revokeObjectURL(url);
                resolve(img);
            };
            img.onerror = (e) => {
                URL.revokeObjectURL(url);
                reject(e);
            };
            img.src = url;
        });
    }

    async function compressImageFile(file) {
        if (!file || !file.type || !file.type.startsWith('image/')) return null;

        const img = await loadImageFromFile(file);
        let w = img.naturalWidth || img.width;
        let h = img.naturalHeight || img.height;
        if (w <= 0 || h <= 0) return null;

        const ratio = Math.min(1, MAX_DIM / Math.max(w, h));
        w = Math.max(1, Math.round(w * ratio));
        h = Math.max(1, Math.round(h * ratio));

        const canvas = document.createElement('canvas');
        canvas.width = w;
        canvas.height = h;
        const ctx = canvas.getContext('2d');
        ctx.imageSmoothingEnabled = true;
        ctx.imageSmoothingQuality = 'high';
        ctx.drawImage(img, 0, 0, w, h);

        const targetMime = USE_WEBP ? 'image/webp' : 'image/jpeg';
        const ext = USE_WEBP ? 'webp' : 'jpg';
        let dataUrl = canvas.toDataURL(targetMime, 0.85);

        const approxBytes = (b64) => Math.round((b64.length - (b64.indexOf(',') + 1)) * 0.75);
        if (approxBytes(dataUrl) > MAX_BYTES) {
            const ratio2 = Math.min(1, 1250 / Math.max(w, h));
            if (ratio2 < 1) {
                canvas.width = Math.max(1, Math.round(w * ratio2));
                canvas.height = Math.max(1, Math.round(h * ratio2));
                const ctx2 = canvas.getContext('2d');
                ctx2.imageSmoothingEnabled = true;
                ctx2.imageSmoothingQuality = 'high';
                ctx2.drawImage(img, 0, 0, canvas.width, canvas.height);
            }
            dataUrl = canvas.toDataURL(targetMime, 0.74);
        }

        const baseName = (file.name ? file.name.replace(/\.[^.]+$/, '') : 'captura')
            .replace(/[^A-Za-z0-9_\-]/g, '_')
            .slice(0, 36) || 'captura';

        return {
            vchNombreOriginal: `${baseName}.${ext}`,
            vchMimeType: targetMime,
            vchBase64Data: dataUrl,
            iBytes: approxBytes(dataUrl)
        };
    }

    async function processFileList(files, dotNetRef, slotKey) {
        if (!files || !files.length || !dotNetRef) return;
        const items = [];
        for (let i = 0; i < Math.min(files.length, 4); i++) {
            const f = files[i];
            if (!f || !f.type || !f.type.startsWith('image/')) continue;
            try {
                const compressed = await compressImageFile(f);
                if (compressed) items.push(compressed);
            } catch { }
        }
        if (items.length > 0) {
            await dotNetRef.invokeMethodAsync('OnImagenesAdjuntadasDesdeJs', slotKey, items);
        }
    }

    // Interceptor global delegante por atributo data-ofia-dropzone="<slotKey>"
    // Funciona automáticamente sin depender de ElementReference ni re-renders de Blazor.
    let globalInstalled = false;
    let activeDotNetRef = null;

    function ensureGlobalListeners() {
        if (globalInstalled) return;
        globalInstalled = true;

        document.addEventListener('paste', async (ev) => {
            if (!activeDotNetRef) return;
            const zone = ev.target && ev.target.closest ? ev.target.closest('[data-ofia-slot]') : null;
            if (!zone) return;

            const cd = ev.clipboardData;
            if (!cd || !cd.items) return;

            const imgFiles = [];
            for (let i = 0; i < cd.items.length; i++) {
                const it = cd.items[i];
                if (it.kind === 'file' && it.type && it.type.startsWith('image/')) {
                    const f = it.getAsFile();
                    if (f) imgFiles.push(f);
                }
            }

            if (imgFiles.length > 0) {
                ev.preventDefault();
                const slot = zone.getAttribute('data-ofia-slot') || 'CONSULTA';
                await processFileList(imgFiles, activeDotNetRef, slot);
            }
        });

        document.addEventListener('dragover', (ev) => {
            const zone = ev.target && ev.target.closest ? ev.target.closest('[data-ofia-slot]') : null;
            if (!zone) return;
            if (ev.dataTransfer && Array.from(ev.dataTransfer.types || []).includes('Files')) {
                ev.preventDefault();
                zone.classList.add('ios-dropzone-over');
            }
        });

        document.addEventListener('dragleave', (ev) => {
            const zone = ev.target && ev.target.closest ? ev.target.closest('[data-ofia-slot]') : null;
            if (zone && (!ev.relatedTarget || !zone.contains(ev.relatedTarget))) {
                zone.classList.remove('ios-dropzone-over');
            }
        });

        document.addEventListener('drop', async (ev) => {
            if (!activeDotNetRef) return;
            const zone = ev.target && ev.target.closest ? ev.target.closest('[data-ofia-slot]') : null;
            if (!zone) return;
            zone.classList.remove('ios-dropzone-over');
            if (!ev.dataTransfer || !ev.dataTransfer.files || ev.dataTransfer.files.length === 0) return;

            const hasImg = Array.from(ev.dataTransfer.files).some(f => f.type && f.type.startsWith('image/'));
            if (!hasImg) return;

            ev.preventDefault();
            const slot = zone.getAttribute('data-ofia-slot') || 'CONSULTA';
            await processFileList(ev.dataTransfer.files, activeDotNetRef, slot);
        });
    }

    function register(dotNetRef) {
        activeDotNetRef = dotNetRef;
        ensureGlobalListeners();
    }

    function pickFiles(slotKey) {
        if (!activeDotNetRef) return;
        const input = document.createElement('input');
        input.type = 'file';
        input.accept = 'image/png,image/jpeg,image/webp';
        input.multiple = true;
        input.style.display = 'none';
        input.onchange = async () => {
            try {
                if (input.files && input.files.length > 0) {
                    await processFileList(input.files, activeDotNetRef, slotKey || 'CONSULTA');
                }
            } finally {
                input.remove();
            }
        };
        document.body.appendChild(input);
        input.click();
    }

    return { register, pickFiles };
})();
