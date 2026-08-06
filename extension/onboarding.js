const status = document.querySelector(".status");
const title = document.querySelector("#status-title");
const detail = document.querySelector("#status-detail");

chrome.runtime.sendMessage({ type: "check-native-host" }, (response) => {
  if (chrome.runtime.lastError || !response?.ok) {
    status.classList.add("error");
    title.textContent = "Native companion not found";
    detail.textContent = "Run install.ps1 from the Windowfull release, reload this extension, and refresh this page.";
    return;
  }

  status.classList.add("ready");
  title.textContent = "Ready";
  detail.textContent = `Native companion ${response.version} is connected.`;
});
