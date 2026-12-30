const REFRESH_MS = 5000;
const byId = (id) => document.getElementById(id);
const time = new Intl.DateTimeFormat(undefined, { month: "short", day: "numeric", hour: "2-digit", minute: "2-digit" });
let doorNames = new Map();
let selectedAlert = null;

async function getJson(url) {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`${url} returned ${response.status}`);
  return response.json();
}

// textContent never runs HTML, so data from a door controller cannot inject a script.
function cell(text, className) {
  const td = document.createElement("td");
  td.textContent = text;
  if (className) td.className = className;
  return td;
}

function fill(tbody, rows, columns, emptyText) {
  if (rows.length === 0) {
    const row = document.createElement("tr");
    const td = cell(emptyText, "empty");
    td.colSpan = columns;
    row.append(td);
    rows = [row];
  }
  tbody.replaceChildren(...rows);
}

function alertRow(alert) {
  const row = document.createElement("tr");
  const action = document.createElement("td");
  if (alert.acknowledgedAt) {
    action.textContent = `Acknowledged by ${alert.acknowledgedBy}`;
  } else {
    const button = document.createElement("button");
    button.textContent = "Acknowledge";
    button.addEventListener("click", () => openDialog(alert));
    action.append(button);
  }
  row.append(cell(alert.severity, alert.severity), cell(alert.message, "wide"), cell(alert.rule),
    cell(time.format(new Date(alert.raisedAt))), action);
  return row;
}

function readRow(read) {
  const row = document.createElement("tr");
  row.append(cell(time.format(new Date(read.occurredAt))), cell(read.badgeId),
    cell(doorNames.get(read.doorId) ?? read.doorId),
    cell(read.granted ? "Granted" : "Refused", read.granted ? "" : "no"));
  return row;
}

function drawChart(stats) {
  const byHour = new Map(stats.map((s) => [new Date(s.hour).getTime(), s]));
  const hour = 3600000;
  const current = Math.floor(Date.now() / hour) * hour;
  const hours = Array.from({ length: 24 }, (_, i) => current - (23 - i) * hour);
  const highest = Math.max(1, ...stats.map((s) => s.granted + s.denied));

  byId("chart").replaceChildren(...hours.map((h) => {
    const { granted = 0, denied = 0 } = byHour.get(h) ?? {};
    const bar = document.createElement("div");
    bar.className = "bar";
    bar.title = `${time.format(new Date(h))}: ${granted} granted, ${denied} refused`;
    for (const [name, value] of [["refused", denied], ["granted", granted]]) {
      const part = document.createElement("i");
      part.className = name;
      part.style.height = `${(value / highest) * 100}%`;
      bar.append(part);
    }
    return bar;
  }));
}

async function refresh() {
  try {
    const openOnly = byId("openOnly").checked;
    const [summary, alerts, events, stats] = await Promise.all([
      getJson("/api/summary"),
      getJson(`/api/alerts?openOnly=${openOnly}&limit=20`),
      getJson("/api/events?pageSize=12"),
      getJson("/api/stats/hourly?hours=24"),
    ]);
    byId("open").textContent = summary.openAlerts;
    byId("high").textContent = summary.highSeverityOpen;
    byId("events").textContent = summary.eventsLast24Hours;
    byId("denied").textContent = summary.deniedLast24Hours;
    fill(byId("alerts"), alerts.map(alertRow), 5, "No alerts to show.");
    fill(byId("reads"), events.items.map(readRow), 4, "No badge reads yet.");
    drawChart(stats);
    byId("status").textContent = `Updated ${new Date().toLocaleTimeString()}`;
  } catch (error) {
    byId("status").textContent = "Could not reach the API. Retrying.";
    console.error(error);
  }
}

function openDialog(alert) {
  selectedAlert = alert;
  byId("ackMessage").textContent = alert.message;
  byId("ackError").textContent = "";
  byId("ackDialog").showModal();
}

byId("ackCancel").addEventListener("click", () => byId("ackDialog").close());
byId("openOnly").addEventListener("change", refresh);
byId("ackForm").addEventListener("submit", async (event) => {
  event.preventDefault();
  const response = await fetch(`/api/alerts/${selectedAlert.id}/acknowledge`, {
    method: "POST",
    headers: { "content-type": "application/json", "x-api-key": byId("ackKey").value },
    body: JSON.stringify({ by: byId("ackBy").value }),
  });
  if (response.ok || response.status === 409) {
    byId("ackDialog").close();
    await refresh();
  } else {
    byId("ackError").textContent = response.status === 401 ? "That API key is not right." : "Could not acknowledge the alert.";
  }
});

async function start() {
  try {
    doorNames = new Map((await getJson("/api/doors")).map((d) => [d.id, d.name]));
  } catch (error) {
    console.error(error);
  }
  await refresh();
  setInterval(refresh, REFRESH_MS);
}

start();
