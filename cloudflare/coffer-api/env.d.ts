// `wrangler types` leaves out secrets, and both Env types need them.
interface Env {
  ADMIN_TOKEN?: string;
  REPORTER_SALT?: string;
}

declare namespace Cloudflare {
  interface Env {
    ADMIN_TOKEN?: string;
  REPORTER_SALT?: string;
  }
}
