"use strict";

const path = "/realms/fanasa/account/password-change";
const stateKey = "fanasa.passwordChange.state";
const status = document.getElementById("password-change-status");
const retry = document.getElementById("password-change-retry");

function base64Url(bytes) {
    return btoa(String.fromCharCode(...bytes))
        .replaceAll("+", "-")
        .replaceAll("/", "_")
        .replace(/=+$/, "");
}

function showResult(params) {
    const state = sessionStorage.getItem(stateKey);
    if (!state || params.get("state") !== state) {
        status.textContent = "اعتبار درخواست تغییر رمز تأیید نشد.";
        retry.hidden = false;
        return;
    }

    sessionStorage.removeItem(stateKey);
    switch (params.get("kc_action_status")) {
        case "success":
            status.textContent = "رمز عبور تغییر کرد. این تب را ببندید و به برنامه برگردید.";
            return;
        case "cancelled":
            status.textContent = "درخواست تغییر رمز لغو شد.";
            break;
        default:
            status.textContent = "تغییر رمز عبور تأیید نشد.";
    }
    retry.hidden = false;
}

async function start() {
    const result = new URLSearchParams(location.search);
    if (result.size) {
        showResult(result);
        return;
    }

    const state = base64Url(crypto.getRandomValues(new Uint8Array(32)));
    const verifier = base64Url(crypto.getRandomValues(new Uint8Array(32)));
    const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(verifier));
    const authorize = new URL("/realms/fanasa/protocol/openid-connect/auth", location.origin);
    // Keycloak requires an S256 challenge for account-console. This action returns no code or token.
    authorize.search = new URLSearchParams({
        client_id: "account-console",
        response_type: "none",
        response_mode: "query",
        scope: "openid",
        redirect_uri: new URL(path, location.origin).href,
        prompt: "login",
        kc_action: "UPDATE_PASSWORD",
        code_challenge_method: "S256",
        code_challenge: base64Url(new Uint8Array(digest)),
        state,
    });
    sessionStorage.setItem(stateKey, state);
    location.replace(authorize.href);
}

start().catch(() => {
    status.textContent = "باز کردن فرم تغییر رمز ممکن نبود.";
    retry.hidden = false;
});
