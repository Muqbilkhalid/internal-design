#!/usr/bin/env bash
# CI only (p12 CR-4): prints a NEW throw-away ES256 (P-256) private key as base64 PKCS#8 DER, the same format
# `DbTool gen-jwt-key` stores in user-secrets (Jwt:PrivateKey). A fresh key per run, never stored: not a secret.
# Call it as `bash infra/ci/jwt-key.sh` (no chmod needed). Needs openssl (on GitHub runners and in Git Bash).
set -euo pipefail
# Explicit PKCS#8 conversion: some openssl builds write SEC1 ("EC PRIVATE KEY"), which .NET's ImportPkcs8PrivateKey refuses.
openssl ecparam -name prime256v1 -genkey -noout \
  | openssl pkcs8 -topk8 -nocrypt -outform DER \
  | base64 | tr -d '\r\n'
