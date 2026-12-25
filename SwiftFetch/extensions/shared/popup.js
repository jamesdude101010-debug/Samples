const state = document.querySelector("#state");
chrome.runtime.sendNativeMessage("com.swiftfetch.host", { v: 1, id: crypto.randomUUID(), type: "ping" }, (reply) => {
  state.dataset.ok = !chrome.runtime.lastError;
  state.textContent = chrome.runtime.lastError ? "Can’t connect to Velorin" : "Connected to Velorin";
});
