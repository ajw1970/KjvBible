// Versioned cache of this build. A new publish changes the cache name and drops the old one.
// Navigations try the network first. /api is never handled here, so it is never cached.
self.importScripts("./service-worker-assets.js");
self.addEventListener("install", event => event.waitUntil(onInstall()));
self.addEventListener("activate", event => event.waitUntil(onActivate()));
self.addEventListener("fetch", event => {
    if (event.request.method !== "GET") {
        return;
    }

    const url = new URL(event.request.url);
    if (url.origin !== self.location.origin || url.pathname.startsWith("/api/")) {
        return;
    }

    event.respondWith(onFetch(event));
});

const cacheNamePrefix = "bible-bookmarks-";
const cacheName = `${cacheNamePrefix}${self.assetsManifest.version}`;
const offlineAssetsInclude = [/\.dll$/, /\.pdb$/, /\.wasm/, /\.html/, /\.js$/, /\.json$/, /\.css$/, /\.woff2?$/, /\.png$/, /\.svg$/, /\.ico$/, /\.webmanifest$/, /\.blat$/, /\.dat$/, /\.webcil$/];
const offlineAssetsExclude = [/^service-worker\.js$/];

async function onInstall() {
    self.skipWaiting();
    const assets = self.assetsManifest.assets
        .filter(asset => offlineAssetsInclude.some(pattern => pattern.test(asset.url)))
        .filter(asset => !offlineAssetsExclude.some(pattern => pattern.test(asset.url)))
        .map(asset => new Request(asset.url, { integrity: asset.hash, cache: "no-cache" }));
    const cache = await caches.open(cacheName);
    await cache.addAll(assets);
}

async function onActivate() {
    const keys = await caches.keys();
    await Promise.all(keys
        .filter(key => key.startsWith(cacheNamePrefix) && key !== cacheName)
        .map(key => caches.delete(key)));
    await self.clients.claim();
}

async function onFetch(event) {
    if (event.request.mode === "navigate") {
        try {
            return await fetch(event.request);
        } catch (error) {
            const cache = await caches.open(cacheName);
            const cached = await cache.match("index.html");
            if (cached) {
                return cached;
            }

            throw error;
        }
    }

    const cache = await caches.open(cacheName);
    const cached = await cache.match(event.request);
    return cached || fetch(event.request);
}
