import { bootstrapApplication } from "@angular/platform-browser";
import { Component, DestroyRef, inject, signal } from "@angular/core";
import { FormsModule } from "@angular/forms";
import dict from "./localization.json";

type Code = keyof typeof dict.translations.vi.services;
type Prompt = { id: string; number: string };
type ErrorKey = "unavailable" | "device" | "expired" | "full" | "invalid";
class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly key: string,
  ) {
    super(key);
  }
}
async function api<T>(
  path: string,
  body?: unknown,
  device?: string,
): Promise<T> {
  const headers: Record<string, string> = {};
  if (device) headers["X-Device-Key"] = device;
  if (body !== undefined) headers["Content-Type"] = "application/json";
  const res = await fetch(path, {
    method: body === undefined ? "GET" : "POST",
    headers,
    body: body === undefined ? undefined : JSON.stringify(body),
    cache: "no-store",
  });
  if (!res.ok) {
    const err = await res.json().catch(() => null);
    throw new ApiError(res.status, err?.errorCode ?? "");
  }
  return (await res.json()) as T;
}

@Component({
  selector: "queue-app",
  imports: [FormsModule],
  templateUrl: "./view.html",
})
class App {
  readonly locale = signal<"vi" | "en">("vi");
  get localization() {
    return dict.translations[this.locale()];
  }
  readonly mode =
    location.pathname === "/board"
      ? "board"
      : location.pathname.startsWith("/rating/")
        ? "rating"
        : "kiosk";
  readonly counter = Number(location.pathname.split("/")[2]);
  private device = "";
  readonly codes = Object.keys(dict.translations.vi.services) as Code[];
  readonly available = signal<Code[]>([]);
  readonly board = signal<{ counter: number; number: string }[]>([]);
  readonly prompt = signal<Prompt | null>(null);
  readonly ticket = signal("");
  readonly notice = signal<ErrorKey | null>(null);
  readonly busy = signal(false);
  readonly thanks = signal(false);
  phone = "";
  selected: Code | null = null;
  score = 0;
  comment = "";
  private requestId = crypto.randomUUID();
  private lastTouch = Date.now();
  private pollBusy = false;
  constructor() {
    if (this.mode === "rating") {
      const key = "queue-device-" + this.counter;
      const token = location.hash.slice(1);
      if (token) {
        sessionStorage.setItem(key, token);
        history.replaceState(null, "", location.pathname);
      }
      this.device = sessionStorage.getItem(key) ?? "";
    }
    void this.poll();
    const poll = setInterval(() => void this.poll(), 3000);
    const idle = setInterval(() => {
      if (
        this.mode === "kiosk" &&
        !this.busy() &&
        Date.now() - this.lastTouch > (this.ticket() ? 20000 : 90000)
      )
        this.reset();
    }, 1000);
    inject(DestroyRef).onDestroy(() => {
      clearInterval(poll);
      clearInterval(idle);
    });
  }
  language(l: "vi" | "en") {
    this.locale.set(l);
    document.documentElement.lang = l;
    this.touch();
  }
  touch() {
    this.lastTouch = Date.now();
  }
  choose(c: Code) {
    if (c !== this.selected) this.requestId = crypto.randomUUID();
    this.selected = c;
    this.touch();
  }
  identityChanged() {
    this.requestId = crypto.randomUUID();
    this.touch();
  }
  reset() {
    this.phone = "";
    this.selected = null;
    this.ticket.set("");
    this.notice.set(null);
    this.requestId = crypto.randomUUID();
    this.touch();
  }
  fail(e: unknown) {
    this.notice.set(
      e instanceof ApiError && e.status === 401
        ? "device"
        : e instanceof ApiError && e.key === "RATING_EXPIRED"
          ? "expired"
          : e instanceof ApiError && e.key === "SERVICE_CLOSED"
            ? "full"
            : "unavailable",
    );
  }
  async poll() {
    if (this.pollBusy || this.busy()) return;
    this.pollBusy = true;
    try {
      if (this.mode === "kiosk")
        this.available.set(await api<Code[]>("/public/services"));
      else if (this.mode === "board")
        this.board.set(
          await api<{ counter: number; number: string }[]>("/public/board"),
        );
      else {
        const p = await api<Prompt | null>(
          "/devices/" + this.counter + "/rating",
          undefined,
          this.device,
        );
        if (p?.id !== this.prompt()?.id) {
          this.score = 0;
          this.comment = "";
          this.thanks.set(false);
        }
        this.prompt.set(p);
      }
      if (this.notice() === "unavailable") this.notice.set(null);
    } catch (e) {
      this.fail(e);
    } finally {
      this.pollBusy = false;
    }
  }
  async issue() {
    if (this.busy() || !this.selected) return;
    if (!/^(0[0-9]{9}|[0-9]{12})$/.test(this.phone.trim())) {
      this.notice.set("invalid");
      return;
    }
    this.busy.set(true);
    try {
      const result = await api<{ number: string }>("/public/tickets", {
        requestId: this.requestId,
        identifier: this.phone.trim(),
        service: this.selected,
      });
      this.phone = "";
      this.ticket.set(result.number);
      this.notice.set(null);
      this.touch();
    } catch (e) {
      this.fail(e);
    } finally {
      this.busy.set(false);
    }
  }
  async rate(skip: boolean) {
    const p = this.prompt();
    if (!p || this.busy() || (!skip && !this.score)) return;
    this.busy.set(true);
    try {
      await api(
        "/devices/" + this.counter + "/rating",
        {
          id: p.id,
          score: skip ? null : this.score,
          comment: skip ? null : this.comment,
        },
        this.device,
      );
      this.prompt.set(null);
      this.score = 0;
      this.comment = "";
      this.thanks.set(true);
      this.notice.set(null);
    } catch (e) {
      this.fail(e);
    } finally {
      this.busy.set(false);
    }
  }
}
bootstrapApplication(App).catch(() => {
  const locale = document.documentElement.lang === "en" ? "en" : "vi";
  document.body.textContent = dict.translations[locale].unavailable;
});
