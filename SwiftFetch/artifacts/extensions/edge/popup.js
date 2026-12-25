const state = document.querySelector("#state");
chrome.runtime.sendNativeMessage("com.swiftfetch.host", { v: 1, id: crypto.randomUUID(), type: "ping" }, (reply) => {
  state.textContent = chrome.runtime.lastError ? "Native host unavailable" : "Native host connected";
});
