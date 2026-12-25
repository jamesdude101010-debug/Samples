import { captureUrl, message, validateReply } from "./protocol.js";

let nativePort = null;
let reconnectTimer = null;
const pendingDownloads = new Map();

export function connectNative() {
  nativePort?.disconnect();
  nativePort = chrome.runtime.connectNative("com.swiftfetch.host");
  nativePort.onMessage.addListener(onNativeMessage);
  nativePort.onDisconnect.addListener(() => {
    nativePort = null;
    pendingDownloads.clear();
    reconnectTimer ??= setTimeout(() => {
      reconnectTimer = null;
      connectNative();
    }, 1500);
  });
  nativePort.postMessage(message("hello", { extVersion: chrome.runtime.getManifest().version, browser: navigator.userAgent }));
}

function onNativeMessage(reply) {
  if (!validateReply(reply)) console.warn("Rejected invalid SwiftFetch native-host reply.");
  if (reply && pendingDownloads.has(reply.id)) {
    const browserDownloadId = pendingDownloads.get(reply.id);
    pendingDownloads.delete(reply.id);
    if (reply.type === "download.added" && reply.ok)
      chrome.downloads.cancel(browserDownloadId, () => {
        if (chrome.runtime.lastError)
          console.warn("SwiftFetch accepted the download but the browser download could not be canceled:", chrome.runtime.lastError.message);
      });
  }
}

export function sendDownload(download, browserDownloadId = null) {
  if (!nativePort || !captureUrl(download.url)) return false;
  const request = message("download.add", {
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

chrome.runtime.onInstalled.addListener(connectNative);
chrome.runtime.onStartup.addListener(connectNative);

chrome.contextMenus?.create({
  id: "swiftfetch-download",
  title: "Download with SwiftFetch",
  contexts: ["link", "video", "audio", "image"]
});

chrome.contextMenus?.onClicked.addListener((info) => {
  if (info.menuItemId === "swiftfetch-download") {
    sendDownload({ url: info.linkUrl || info.srcUrl });
  }
});

chrome.downloads?.onCreated.addListener((item) => {
  const url = item.finalUrl || item.url;
  if (!url || !captureUrl(url)) return;
  sendDownload({ url, filename: item.filename }, item.id);
});
