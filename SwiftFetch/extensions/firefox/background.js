let nativePort = null;
let reconnectTimer = null;
const pendingDownloads = new Map();
const api = typeof browser !== "undefined" ? browser : chrome;

function isDownloadUrl(url) {
  return typeof url === "string" && /^(https?|ftp):\/\//i.test(url);
}

function protocolMessage(type, fields = {}) {
  return { v: 1, id: crypto.randomUUID(), type, ...fields };
}

function connectNative() {
  nativePort?.disconnect();
  nativePort = api.runtime.connectNative("com.swiftfetch.host");
  nativePort.onMessage.addListener((reply) => {
    if (!reply || reply.v !== 1 || typeof reply.id !== "string" || typeof reply.type !== "string")
      console.warn("Rejected invalid SwiftFetch native-host reply.");
    if (reply && pendingDownloads.has(reply.id)) {
      const browserDownloadId = pendingDownloads.get(reply.id);
      pendingDownloads.delete(reply.id);
      if (reply.type === "download.added" && reply.ok)
        api.downloads.cancel(browserDownloadId).catch((error) =>
          console.warn("SwiftFetch accepted the download but the browser download could not be canceled:", error));
    }
  });
  nativePort.onDisconnect.addListener(() => {
    nativePort = null;
    pendingDownloads.clear();
    reconnectTimer ??= setTimeout(() => {
      reconnectTimer = null;
      connectNative();
    }, 1500);
  });
  nativePort.postMessage(protocolMessage("hello", {
    extVersion: api.runtime.getManifest().version,
    browser: navigator.userAgent
  }));
}

function sendDownload(download, browserDownloadId = null) {
  if (!nativePort || !isDownloadUrl(download.url)) return false;
  const request = protocolMessage("download.add", {
    url: download.url,
    referrer: download.referrer,
    fileName: download.filename,
    mime: download.mime,
    silent: false
  });
  if (browserDownloadId !== null) pendingDownloads.set(request.id, browserDownloadId);
  nativePort.postMessage(request);
  return true;
}

api.runtime.onInstalled.addListener(connectNative);
api.runtime.onStartup.addListener(connectNative);

api.contextMenus.create({
  id: "swiftfetch-download",
  title: "Download with SwiftFetch",
  contexts: ["link", "video", "audio", "image"]
});

api.contextMenus.onClicked.addListener((info) => {
  if (info.menuItemId === "swiftfetch-download")
    sendDownload({ url: info.linkUrl || info.srcUrl });
});

api.downloads.onCreated.addListener((item) => {
  const url = item.finalUrl || item.url;
  if (!isDownloadUrl(url)) return;
  sendDownload({ url, filename: item.filename }, item.id);
});

connectNative();
