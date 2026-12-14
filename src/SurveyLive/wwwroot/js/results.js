const results = document.querySelector("#session-results");
const statusLine = document.querySelector("#connection");
const session = Number(results.dataset.session);
const live = window.signalR
  ? new window.signalR.HubConnectionBuilder()
      .withUrl("/live")
      .withAutomaticReconnect()
      .build()
  : null;
const pollingMessage = "Периодично опресняване на резултатите.";
let pending = false;
let refreshing = false;
let fallback;
let closed = false;

async function updateChart() {
  pending = true;
  if (refreshing) return;
  refreshing = true;
  try {
    while (pending) {
      pending = false;
      const response = await fetch(location.pathname + "?chartOnly=true", {
        cache: "no-store",
      });
      if (!response.ok) throw new Error();
      const html = await response.text();
      // Keep the host's focused close button in place when just the counts change.
      const fragment = document.createElement("template");
      fragment.innerHTML = html;
      const next = fragment.content.querySelector(".session-bar");
      if (
        next.dataset.active ===
        results.querySelector(".session-bar").dataset.active
      ) {
        next.remove();
        while (results.lastChild !== results.firstElementChild)
          results.lastChild.remove();
        results.append(fragment.content);
      } else {
        results.replaceChildren(fragment.content);
      }
      if (results.querySelector("[data-active=false]")) {
        closed = true;
        clearInterval(fallback);
        await live?.stop();
        statusLine.textContent = "";
      }
    }
  } catch {
    statusLine.textContent =
      "Връзката е прекъсната. Следва автоматичен нов опит.";
  } finally {
    refreshing = false;
  }
}

async function watch() {
  try {
    await live.invoke("Watch", session);
    statusLine.textContent = "Резултатите се обновяват на живо.";
    await updateChart();
  } catch {
    statusLine.textContent = pollingMessage;
    await live.stop();
  }
}

async function connect() {
  if (!live || live.state !== window.signalR.HubConnectionState.Disconnected) return;
  try {
    await live.start();
    await watch();
  } catch {
    statusLine.textContent = pollingMessage;
  }
}

if (results.querySelector("[data-active=true]")) {
  statusLine.textContent = pollingMessage;
  live?.on("Changed", updateChart);
  live?.onreconnected(watch);
  live?.onreconnecting(() => {
    statusLine.textContent = pollingMessage;
  });
  live?.onclose(() => {
    if (!closed) statusLine.textContent = pollingMessage;
  });
  fallback = setInterval(() => {
    updateChart();
    connect();
  }, 15000);
  connect();
}
