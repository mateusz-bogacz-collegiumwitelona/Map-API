<!-- Tytuł PR-a musi mieć format: [#NUMER] Backend: Krótki opis -->

### Overview

<!-- 2-4 zdania: co ten PR wprowadza/zmienia i dlaczego (kontekst, problem, cel). -->

---

### Key Changes

<!-- Pogrupuj zmiany tematycznie. Dla każdej grupy podaj nazwy klas/plików w backtickach i krótki opis. Usuń sekcje, które nie dotyczą tego PR. -->

#### 1. <Nazwa komponentu / funkcji> (`ClassName`, `IInterface`)

* Co zostało dodane / zmienione / usunięte.
* Jak to działa lub co to daje (np. spójne mapowanie odpowiedzi, mniejsze sprzężenie).

#### 2. <Konfiguracja / DI> (`Program.cs`, `DependencyInjection`)

* Co zostało zarejestrowane i z jakim czasem życia (singleton / scoped / transient).

#### 3. <Walidacja / obsługa błędów>

* Jak zmiana wpływa na format odpowiedzi lub kody błędów.

---

### Breaking Changes

<!-- Zmiany niekompatybilne wstecz (kontrakty API, migracje, konfiguracja). Jeśli brak, wpisz "None". -->

None

---

### Acceptance Criteria / Testing

- [ ] Code builds without warnings
- [ ] All tests pass locally and in CI
- [ ] Documentation / Swagger updated
- [ ] Database migrations added (if applicable)
- [ ] Self-review completed
- [ ] Linter (`dotnet format`) passes without changes