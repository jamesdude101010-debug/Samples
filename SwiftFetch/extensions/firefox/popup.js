const state = document.querySelector("#state");
const api = typeof browser !== "undefined" ? browser : chrome;

if (typeof browser !== "undefined") {
  browser.runtime.sendNativeMessage("com.swiftfetch.host", {
    v: 1,
    id: crypto.randomUUID(),
    type: "ping"
  }).then(() => { state.dataset.ok = true; state.textContent = "Connected to Velorin"; },
         () => { state.dataset.ok = false; state.textContent = "Can’t connect to Velorin"; });
} else {
  api.runtime.sendNativeMessage("com.swiftfetch.host", {
    v: 1,
    id: crypto.randomUUID(),
    type: "ping"
  }, () => {
    state.dataset.ok = !api.runtime.lastError;
    state.textContent = api.runtime.lastError ? "Can’t connect to Velorin" : "Connected to Velorin";
  });
}
