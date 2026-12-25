const state = document.querySelector("#state");
const api = typeof browser !== "undefined" ? browser : chrome;

if (typeof browser !== "undefined") {
  browser.runtime.sendNativeMessage("com.swiftfetch.host", {
    v: 1,
    id: crypto.randomUUID(),
    type: "ping"
  }).then(() => { state.dataset.ok = true; state.textContent = "Native host connected"; },
         () => { state.dataset.ok = false; state.textContent = "Native host unavailable"; });
} else {
  api.runtime.sendNativeMessage("com.swiftfetch.host", {
    v: 1,
    id: crypto.randomUUID(),
    type: "ping"
  }, () => {
    state.dataset.ok = !api.runtime.lastError;
    state.textContent = api.runtime.lastError ? "Native host unavailable" : "Native host connected";
  });
}
