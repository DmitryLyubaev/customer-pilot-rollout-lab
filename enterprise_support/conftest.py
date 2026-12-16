import pytest


@pytest.fixture(autouse=True)
def local_gateway_token(monkeypatch):
    monkeypatch.setenv("PILOT_SUPPORT_TOKEN", "fixture-proxy")
